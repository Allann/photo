using System.Buffers.Binary;
using System.Text.Json.Serialization;
using ImageMagick;

namespace Photo.Library.Media;

/// <summary>Crop rectangle for image edits.</summary>
public sealed class CropData
{
    public uint X { get; set; }
    public uint Y { get; set; }
    public uint Width { get; set; }
    public uint Height { get; set; }
}

public sealed class ResizeData
{
    public uint? Width { get; set; }
    public uint? Height { get; set; }
}

/// <summary>Image edit parameters as sent by the image editor.</summary>
public sealed class EditParams
{
    [JsonPropertyName("sourceFilePath")] public string SourceFilePath { get; set; } = "";
    [JsonPropertyName("destFilePath")] public string DestFilePath { get; set; } = "";
    [JsonPropertyName("outputFormat")] public string OutputFormat { get; set; } = "";
    [JsonPropertyName("orientation")] public int Orientation { get; set; }
    [JsonPropertyName("flipHorizontal")] public bool FlipHorizontal { get; set; }
    [JsonPropertyName("flipVertical")] public bool FlipVertical { get; set; }
    [JsonPropertyName("rotate")] public int Rotate { get; set; }
    [JsonPropertyName("cropAngle")] public float CropAngle { get; set; }
    [JsonPropertyName("crop")] public CropData Crop { get; set; } = new();
    [JsonPropertyName("resize")] public ResizeData Resize { get; set; } = new();
    [JsonPropertyName("quality")] public byte? Quality { get; set; }
    [JsonPropertyName("filter")] public string? Filter { get; set; }
    [JsonPropertyName("brightness")] public int? Brightness { get; set; }
    [JsonPropertyName("contrast")] public float? Contrast { get; set; }
    [JsonPropertyName("blur")] public float? Blur { get; set; }
    [JsonPropertyName("hue_rotate")] public int? HueRotate { get; set; }
    [JsonPropertyName("saturation")] public float? Saturation { get; set; }
}

[CamelCase]
public sealed class BatchThumbnailStats
{
    public long Processed { get; set; }
    public long Succeeded { get; set; }
    public long Failed { get; set; }
}

/// <summary>Image decoding, thumbnails, previews and edits (t_image, t_heif, t_jxl, t_jpeg).</summary>
public static class ImageUtil
{
    const uint MinShortEdgeDivisor = 4;

    static ImageUtil()
    {
        // Keep ImageMagick's own thread pool small; Lap parallelizes at the file level.
        try { ResourceLimits.Thread = 2; } catch { }
    }

    static string Ext(string path) => Utils.AsciiLower(Utils.GetFileExtension(path) ?? "");

    public static bool IsJpegPath(string path) => Ext(path) is "jpg" or "jpeg" or "jpe" or "jfif";
    public static bool IsHeicPath(string path) => Ext(path) is "heic" or "heif" or "hif";
    public static bool IsAvifPath(string path) => Ext(path) == "avif";
    public static bool IsJxlPath(string path) => Ext(path) == "jxl";
    public static bool IsFfmpegBackedImagePath(string path) => Formats.FfmpegBackedImgs.Contains(Ext(path));
    public static bool ShouldUsePngThumbnail(string path) => Ext(path) is "png" or "gif";

    static bool ShouldGeneratePreviewForFile(string path, long fileType) =>
        fileType == 3 || LibRaw.IsTiffPath(path) || IsJxlPath(path) || IsHeicPath(path) || IsFfmpegBackedImagePath(path) || IsAvifPath(path);

    // ------------------------------------------------------------------------------------
    // Dimensions
    // ------------------------------------------------------------------------------------

    /// <summary>Quick probe of image dimensions without decoding pixels.</summary>
    public static (long Width, long Height) GetImageDimensions(string path)
    {
        if (IsJxlPath(path))
        {
            var info = new MagickImageInfo(path);
            long w = info.Width, h = info.Height;
            if (ExifReader.GetImageOrientation(path) is 5 or 6 or 7 or 8) (w, h) = (h, w);
            return (w, h);
        }
        if (IsFfmpegBackedImagePath(path) || IsHeicPath(path) || IsAvifPath(path))
        {
            var info = new MagickImageInfo(path);
            if (info.Width == 0 || info.Height == 0) throw new PhotoLibraryException("Failed to resolve image dimensions");
            return (info.Width, info.Height);
        }
        if (HeaderSize.TryRead(path, out var hw, out var hh)) return (hw, hh);
        try
        {
            var info = new MagickImageInfo(path);
            return (info.Width, info.Height);
        }
        catch (Exception e) { throw new PhotoLibraryException(e.Message); }
    }

    public static bool TryGetImageDimensions(string path, out long width, out long height)
    {
        try
        {
            (width, height) = GetImageDimensions(path);
            return true;
        }
        catch
        {
            width = height = 0;
            return false;
        }
    }

    /// <summary>RAW display dimensions (after the camera's rotation).</summary>
    public static (long Width, long Height) GetRawDimensions(string path)
    {
        try
        {
            var (w, h, _) = LibRaw.GetRawDimensionsWithFlip(path);
            if (w > 0 && h > 0) return (w, h);
        }
        catch { }
        if (TryGetImageDimensions(path, out var iw, out var ih) && iw > 0 && ih > 0) return (iw, ih);
        if (ExifReader.ReadPermissive(path) is { } exif)
        {
            foreach (var (wt, ht) in new[] { (ExifTag.PixelXDimension, ExifTag.PixelYDimension), (ExifTag.ImageWidth, ExifTag.ImageLength) })
            {
                if (exif.GetField(wt)?.Value.GetUInt(0) is { } w && exif.GetField(ht)?.Value.GetUInt(0) is { } h && w > 0 && h > 0)
                    return (w, h);
            }
        }
        throw new PhotoLibraryException("Failed to resolve RAW dimensions");
    }

    // ------------------------------------------------------------------------------------
    // Capture settings from the full JPEG EXIF (little_exif fallback in the original)
    // ------------------------------------------------------------------------------------

    public sealed record CaptureSettings(string? ExposureTime, string? FNumber, string? FocalLength, string? IsoSpeed);

    public static CaptureSettings ReadCaptureSettingsWithLittleExif(string path)
    {
        if (!IsJpegPath(path)) return new(null, null, null, null);
        try
        {
            var exif = ExifReader.ReadPermissive(path);
            if (exif is null) return new(null, null, null, null);
            double? Rat(ExifTag tag) =>
                exif.GetFieldAny(tag)?.Value is { Type: 5, Rationals: [var r, ..] } && r.Denom != 0 ? (double)r.Num / r.Denom : null;
            string? Iso()
            {
                foreach (var num in new ushort[] { 0x8827, 0x8833 })
                {
                    var f = exif.Fields.FirstOrDefault(x => x.Tag.Number == num && x.Tag.Context == ExifContext.Exif);
                    var v = f?.Value.GetUInt(0);
                    if (v is { } iso && iso != 0) return iso.ToString();
                }
                return null;
            }
            string? Shutter(double? v) => v is { } s && double.IsFinite(s) && s > 0
                ? s >= 1.0 ? $"{ExifData.RustFloat(s)} s" : $"1/{ExifData.RustFloat(1.0 / s)} s"
                : null;
            return new CaptureSettings(
                Shutter(Rat(ExifTag.ExposureTime)),
                Rat(ExifTag.FNumber) is { } fn ? $"f/{ExifData.RustFloat(fn)}" : null,
                Rat(ExifTag.FocalLength) is { } fl ? $"{ExifData.RustFloat(fl)} mm" : null,
                Iso());
        }
        catch { return new(null, null, null, null); }
    }

    // ------------------------------------------------------------------------------------
    // Decoding and encoding helpers
    // ------------------------------------------------------------------------------------

    public static void ApplyOrientation(MagickImage img, int orientation)
    {
        switch (orientation)
        {
            case 2: img.Flop(); break;
            case 3: img.Rotate(180); break;
            case 4: img.Flip(); break;
            case 5: img.Rotate(90); img.Flop(); break;
            case 6: img.Rotate(90); break;
            case 7: img.Rotate(270); img.Flop(); break;
            case 8: img.Rotate(270); break;
        }
        img.ResetPage();
    }

    /// <summary>Keep the short edge ≥ size/4 (never upscaling); the long edge may exceed size.</summary>
    public static (uint W, uint H) ComputeThumbnailDimensions(uint width, uint height, uint size)
    {
        if (width == 0 || height == 0 || size == 0) return (1, 1);
        if (width <= size && height <= size) return (Math.Max(width, 1), Math.Max(height, 1));
        float lng = Math.Max(width, height), shrt = Math.Min(width, height);
        float minShort = Math.Max(size / MinShortEdgeDivisor, 1);
        float fitScale = size / lng;
        float fitShort = shrt * fitScale;
        float scale = fitShort < minShort ? Math.Min(shrt, minShort) / shrt : fitScale;
        uint w = (uint)Math.Max(MathF.Round(width * scale, MidpointRounding.AwayFromZero), 1f);
        uint h = (uint)Math.Max(MathF.Round(height * scale, MidpointRounding.AwayFromZero), 1f);
        return (w, h);
    }

    static void NormalizeColor(MagickImage img)
    {
        try
        {
            if (img.GetColorProfile() is { } profile && profile.ColorSpace == ColorSpace.sRGB
                && !(profile.Description?.Contains("sRGB", StringComparison.OrdinalIgnoreCase) ?? false))
                img.TransformColorSpace(ColorProfiles.SRGB);
            else if (img.ColorSpace == ColorSpace.CMYK)
                img.TransformColorSpace(ColorProfiles.SRGB);
        }
        catch { }
        if (img.ColorSpace is not (ColorSpace.sRGB or ColorSpace.Gray or ColorSpace.RGB)) img.ColorSpace = ColorSpace.sRGB;
    }

    /// <summary>Encode as baseline JPEG, dropping alpha (to_rgb8) and metadata; <paramref name="exif"/> is written in its place.</summary>
    public static byte[] EncodeJpeg(MagickImage img, int quality, IExifProfile? exif = null)
    {
        NormalizeColor(img);
        if (img.HasAlpha) img.Alpha(AlphaOption.Off);
        img.Strip();
        if (exif is not null) img.SetProfile(exif);
        img.Depth = 8;
        img.Quality = (uint)quality;
        img.Format = MagickFormat.Jpeg;
        img.Settings.SetDefine(MagickFormat.Jpeg, "sampling-factor", "4:2:0");
        return img.ToByteArray();
    }

    static byte[] EncodePng(MagickImage img)
    {
        NormalizeColor(img);
        img.Strip();
        img.Depth = 8;
        img.Format = MagickFormat.Png;
        return img.ToByteArray();
    }

    static void ResizeTo(MagickImage img, uint size, FilterType filter = FilterType.Triangle)
    {
        var (w, h) = ComputeThumbnailDimensions(img.Width, img.Height, size);
        if (w == img.Width && h == img.Height) return;
        img.FilterType = filter;
        img.Resize(new MagickGeometry(w, h) { IgnoreAspectRatio = true });
    }

    /// <summary>Orient, resize and encode as JPEG (resize_dynamic_image_to_jpeg).</summary>
    public static byte[] ResizeToJpeg(MagickImage img, int orientation, uint size)
    {
        ApplyOrientation(img, orientation);
        ResizeTo(img, size);
        return EncodeJpeg(img, 85);
    }

    /// <summary>Decode an image file; JPEGs use DCT scaling toward <paramref name="sizeHint"/>.</summary>
    public static MagickImage Load(string path, uint sizeHint = 0)
    {
        var settings = new MagickReadSettings();
        if (sizeHint > 0 && IsJpegPath(path)) settings.SetDefine(MagickFormat.Jpeg, "size", $"{sizeHint}x{sizeHint}");
        var img = new MagickImage(path, settings);
        if (img.Format == MagickFormat.Gif || img.AnimationDelay > 0) img.ResetPage();
        if (IsJxlPath(path)) img.AutoOrient();
        return img;
    }

    // ------------------------------------------------------------------------------------
    // Thumbnails and previews
    // ------------------------------------------------------------------------------------

    /// <summary>Thumbnail for a regular image file (JPEG/PNG bytes), orientation applied.</summary>
    public static byte[]? GetImageThumbnail(string path, int orientation, int thumbnailSize)
    {
        uint size = (uint)Math.Max(thumbnailSize, 0);
        if (IsJxlPath(path))
        {
            using var jxl = Load(path);
            return ResizeToJpeg(jxl, 1, size);
        }
        if (IsFfmpegBackedImagePath(path))
        {
            // PSD/EXR/HDR/TGA/DDS/QOI/JPEG 2000/DPX decode through ImageMagick directly.
            using var other = new MagickImage(path);
            other.AutoOrient();
            return ResizeToJpeg(other, 1, size);
        }
        if (LibRaw.IsTiffPath(path))
        {
            try
            {
                if (LibRaw.GetRawThumbnail(path, thumbnailSize, false) is { } tiffThumb) return tiffThumb;
            }
            catch { }
        }

        try
        {
            using var img = Load(path, size);
            if (ShouldUsePngThumbnail(path))
            {
                ApplyOrientation(img, orientation);
                ResizeTo(img, size);
                return EncodePng(img);
            }
            return ResizeToJpeg(img, orientation, size);
        }
        catch (Exception e) when (e is MagickException)
        {
            // Some AVIF variants can fail; retry via ffmpeg when it is available.
            if (!OperatingSystem.IsMacOS())
            {
                try
                {
                    if (Video.GetVideoThumbnailSync(path, thumbnailSize, null, null) is { } data) return data;
                }
                catch { }
            }
            else if (Platform.ThumbnailWithSips(path, thumbnailSize) is { } sips) return sips;
            throw new PhotoLibraryException($"Failed to decode image: {e.Message}");
        }
    }

    /// <summary>Thumbnail for a RAW file (rendered or embedded preview), with fallbacks.</summary>
    public static byte[]? GetRawThumbnail(string path, int orientation, int thumbnailSize, bool preferEmbedded)
    {
        try
        {
            if (LibRaw.GetRawThumbnail(path, thumbnailSize, preferEmbedded) is { } data) return data;
        }
        catch { }

        // Fallback: EXIF-based embedded JPEG extraction.
        try
        {
            if (SelectEmbeddedJpegForThumbnail(path, (uint)thumbnailSize) is { } preview)
            {
                using var img = new MagickImage(preview);
                return ResizeToJpeg(img, ExifReader.GetOrientationFromBytes(preview), (uint)thumbnailSize);
            }
        }
        catch { }

        if (OperatingSystem.IsMacOS() && Platform.ThumbnailWithSips(path, thumbnailSize) is { } sips) return sips;
        return GetImageThumbnail(path, orientation, thumbnailSize);
    }

    public static byte[]? GetRawPreviewImage(string path, bool preferEmbedded)
    {
        try
        {
            if (LibRaw.GetRawPreviewImage(path, preferEmbedded) is { } data) return data;
        }
        catch { }

        try
        {
            if (SelectEmbeddedJpegForPreview(path) is { } preview)
            {
                using var img = new MagickImage(preview);
                ApplyOrientation(img, ExifReader.GetOrientationFromBytes(preview));
                return EncodeJpeg(img, 85);
            }
        }
        catch { }

        if (OperatingSystem.IsMacOS() && Platform.ThumbnailWithSips(path, 4096) is { } sips) return sips;
        try { return GetImageThumbnail(path, ExifReader.GetImageOrientation(path), 4096); }
        catch { return null; }
    }

    sealed record EmbeddedJpeg(byte[] Data, uint Width, uint Height)
    {
        public uint MaxEdge => Math.Max(Width, Height);
    }

    static List<EmbeddedJpeg> CollectEmbeddedJpegCandidates(string path)
    {
        var candidates = new List<EmbeddedJpeg>();
        if (ExifReader.ReadPermissive(path) is not { } exif) return candidates;
        var buf = exif.Buf;
        for (int ifd = 0; ifd < 8; ifd++)
        {
            var offset = exif.GetField(ExifTag.JpegInterchangeFormat, ifd)?.Value.GetUInt(0);
            var len = exif.GetField(ExifTag.JpegInterchangeFormatLength, ifd)?.Value.GetUInt(0);
            if (offset is not { } o || len is not { } l || l <= 4) continue;
            long end = (long)o + l;
            if (end > buf.Length) continue;
            var data = buf.AsSpan((int)o, (int)l).ToArray();
            if (data[0] != 0xFF || data[1] != 0xD8) continue;
            try
            {
                var info = new MagickImageInfo(data);
                if (Math.Max(info.Width, info.Height) == 0) continue;
                candidates.Add(new EmbeddedJpeg(data, info.Width, info.Height));
            }
            catch { }
        }
        return candidates;
    }

    static byte[]? SelectEmbeddedJpegForPreview(string path)
    {
        var candidates = CollectEmbeddedJpegCandidates(path);
        var (rawW, rawH, _) = LibRaw.GetRawDimensionsWithFlip(path);
        EmbeddedJpeg? selected = null;
        foreach (var c in candidates)
        {
            long dw = Math.Abs((long)c.Width - rawW), dh = Math.Abs((long)c.Height - rawH);
            bool fullSize = dw * 100 <= Math.Max(rawW, 1) && dh * 100 <= Math.Max(rawH, 1);
            if (!fullSize) continue;
            if (selected is null || c.MaxEdge > selected.MaxEdge) selected = c;
        }
        return selected?.Data;
    }

    static byte[]? SelectEmbeddedJpegForThumbnail(string path, uint size)
    {
        var candidates = CollectEmbeddedJpegCandidates(path);
        EmbeddedJpeg? notSmaller = null, smaller = null;
        foreach (var c in candidates)
        {
            if (c.MaxEdge >= size)
            {
                if (notSmaller is null || c.MaxEdge < notSmaller.MaxEdge) notSmaller = c;
            }
            else if (smaller is null || c.MaxEdge > smaller.MaxEdge) smaller = c;
        }
        return (notSmaller ?? smaller)?.Data;
    }

    public static BatchThumbnailStats GenerateDirectoryThumbnails(string dirPath, string outputDir, int thumbnailSize)
    {
        var files = Utils.Walk(dirPath).OfType<FileInfo>().Select(f => f.FullName).ToList();
        try { Directory.CreateDirectory(outputDir); }
        catch (Exception e) { throw new PhotoLibraryException($"Failed to create thumbnail output directory: {e.Message}"); }

        int succeeded = 0;
        foreach (var path in files)
        {
            if (Utils.GetFileType(path) is not (1 or 3) || Utils.GetFileType(path) is not { } fileType) continue;
            try
            {
                int orientation = ExifReader.GetImageOrientation(path);
                var thumb = fileType == 3
                    ? GetRawThumbnail(path, orientation, thumbnailSize, false)
                    : GetImageThumbnail(path, orientation, thumbnailSize);
                if (thumb is null) continue;
                var relative = PathUtil.StripPrefix(path, dirPath) is { Count: > 0 } parts ? Path.Combine(parts.ToArray()) : PathUtil.FileName(path);
                var output = Path.ChangeExtension(Path.Combine(outputDir, relative), "jpg");
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                File.WriteAllBytes(output, thumb);
                succeeded++;
            }
            catch { }
        }
        return new BatchThumbnailStats { Processed = files.Count, Succeeded = succeeded, Failed = files.Count - succeeded };
    }

    // ------------------------------------------------------------------------------------
    // Full-size preview bytes for the viewer (cached for generated previews)
    // ------------------------------------------------------------------------------------

    sealed record CacheEntry((long Size, long Mtime) Signature, bool PreferEmbedded, byte[] Data);

    static readonly object PreviewCacheLock = new();
    static readonly Dictionary<string, CacheEntry> PreviewCache = [];
    static readonly LinkedList<string> PreviewCacheOrder = new();
    const int PreviewCacheMax = 8;

    static (long, long) FileSignature(string path)
    {
        var fi = new FileInfo(path);
        return (fi.Length, new DateTimeOffset(fi.LastWriteTimeUtc).ToUnixTimeMilliseconds());
    }

    public static byte[]? GetHeifPreview(string path, int maxSize)
    {
        try
        {
            using var img = new MagickImage(path);
            // libheif already applies HEIF transformations (rotation/mirroring/crop).
            return ResizeToJpeg(img, 1, (uint)maxSize);
        }
        catch
        {
            return OperatingSystem.IsMacOS() ? Platform.ThumbnailWithSips(path, maxSize) : null;
        }
    }

    static async Task<byte[]?> GeneratedPreviewBytes(string path)
    {
        long fileType = Utils.GetFileType(path) ?? 0;
        if (fileType == 3) return GetRawPreviewImage(path, false);
        if (IsJxlPath(path))
        {
            using var jxl = Load(path);
            return ResizeToJpeg(jxl, 1, 4096);
        }
        if (LibRaw.IsTiffPath(path))
            return GetRawPreviewImage(path, false) ?? (OperatingSystem.IsMacOS() ? Platform.ThumbnailWithSips(path, 4096) : null);
        if (IsHeicPath(path)) return GetHeifPreview(path, 4096);
        if (IsFfmpegBackedImagePath(path)) return GetImageThumbnail(path, 1, 4096);
        if (IsAvifPath(path)) return GetImageThumbnail(path, ExifReader.GetImageOrientation(path), 4096);
        await Task.CompletedTask;
        return null;
    }

    public static async Task<byte[]> GetFileImageBytesCached(string path, bool preferEmbeddedRawPreview)
    {
        long fileType = Utils.GetFileType(path) ?? 0;
        (long, long)? signature = null;
        if (ShouldGeneratePreviewForFile(path, fileType))
        {
            try { signature = FileSignature(path); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to read file metadata for cache: {e.Message}"); }
            lock (PreviewCacheLock)
            {
                if (PreviewCache.TryGetValue(path, out var entry))
                {
                    if (entry.Signature == signature && entry.PreferEmbedded == preferEmbeddedRawPreview)
                    {
                        PreviewCacheOrder.Remove(path);
                        PreviewCacheOrder.AddLast(path);
                        return entry.Data;
                    }
                    PreviewCache.Remove(path);
                    PreviewCacheOrder.Remove(path);
                }
            }
        }

        byte[] data;
        if (fileType == 3)
            data = GetRawPreviewImage(path, preferEmbeddedRawPreview) ?? throw new PhotoLibraryException($"Failed to resolve RAW preview image: {path}");
        else if (IsJxlPath(path))
        {
            using var jxl = Load(path);
            data = ResizeToJpeg(jxl, 1, 4096);
        }
        else if (IsHeicPath(path))
            data = GetHeifPreview(path, 4096) ?? throw new PhotoLibraryException($"Failed to resolve HEIC preview image: {path}");
        else if (IsFfmpegBackedImagePath(path))
            data = GetImageThumbnail(path, 1, 4096) ?? throw new PhotoLibraryException($"Failed to resolve FFmpeg-backed preview image: {path}");
        else if (IsAvifPath(path))
            // WebView2 and WebKit decode AVIF natively on Windows/macOS; convert elsewhere.
            data = OperatingSystem.IsLinux()
                ? GetImageThumbnail(path, ExifReader.GetImageOrientation(path), 4096) ?? throw new PhotoLibraryException($"Failed to resolve AVIF preview image: {path}")
                : await File.ReadAllBytesAsync(path);
        else if (LibRaw.IsTiffPath(path))
            data = GetRawPreviewImage(path, false) ?? await File.ReadAllBytesAsync(path);
        else
        {
            try { data = await File.ReadAllBytesAsync(path); }
            catch (Exception e) { throw new PhotoLibraryException($"Failed to read the image: {e.Message}"); }
        }

        if (signature is { } sig)
        {
            lock (PreviewCacheLock)
            {
                PreviewCache[path] = new CacheEntry(sig, preferEmbeddedRawPreview, data);
                PreviewCacheOrder.Remove(path);
                PreviewCacheOrder.AddLast(path);
                while (PreviewCacheOrder.Count > PreviewCacheMax)
                {
                    var oldest = PreviewCacheOrder.First!.Value;
                    PreviewCacheOrder.RemoveFirst();
                    PreviewCache.Remove(oldest);
                }
            }
        }
        return data;
    }

    // ------------------------------------------------------------------------------------
    // Clipboard
    // ------------------------------------------------------------------------------------

    static async Task<byte[]?> ClipboardPreviewPng(List<string> filePaths)
    {
        foreach (var path in filePaths)
        {
            long fileType = Utils.GetFileType(path) ?? 0;
            if (fileType is not (1 or 3)) continue;
            try
            {
                MagickImage img;
                if (ShouldGeneratePreviewForFile(path, fileType))
                {
                    if (await GeneratedPreviewBytes(path) is not { } preview) continue;
                    img = new MagickImage(preview);
                }
                else img = Load(path);
                using (img) return EncodePng(img);
            }
            catch { }
        }
        return null;
    }

    public static async Task<int> CopyFilesToClipboard(List<string> filePaths)
    {
        // The UI limits copying to 10 items; RAW+JPEG pairs expand into two files.
        var files = filePaths.Where(File.Exists).Take(20).ToList();
        if (files.Count == 0) throw new PhotoLibraryException("No valid files to copy");
        var preview = await ClipboardPreviewPng(files);
        Clipboard.CopyFilesAndImage(files, preview);
        return files.Count;
    }

    // ------------------------------------------------------------------------------------
    // Editing
    // ------------------------------------------------------------------------------------

    static async Task<MagickImage> GetEditedImage(EditParams p)
    {
        long fileType = Utils.GetFileType(p.SourceFilePath) ?? 0;
        MagickImage img;
        if (ShouldGeneratePreviewForFile(p.SourceFilePath, fileType))
        {
            var preview = await GeneratedPreviewBytes(p.SourceFilePath)
                          ?? throw new PhotoLibraryException("Failed to resolve editable preview image");
            img = new MagickImage(preview);
        }
        else
        {
            img = new MagickImage(p.SourceFilePath);
            img.ResetPage();
            ApplyOrientation(img, p.Orientation);
        }
        NormalizeColor(img);

        if (p.FlipHorizontal) img.Flop();
        if (p.FlipVertical) img.Flip();
        switch (p.Rotate)
        {
            case 90 or -270: img.Rotate(90); break;
            case 180 or -180: img.Rotate(180); break;
            case 270 or -90: img.Rotate(270); break;
        }
        img.ResetPage();

        // Straighten: rotate to an axis-aligned bounding box the crop indexes into.
        if (p.CropAngle != 0f)
        {
            var rotated = await Task.Run(() => RotateArbitrary(img, p.CropAngle));
            img.Dispose();
            img = rotated;
        }

        if (p.Crop.Width > 0 && p.Crop.Height > 0)
        {
            uint x = Math.Min(p.Crop.X, img.Width), y = Math.Min(p.Crop.Y, img.Height);
            uint w = Math.Min(p.Crop.Width, img.Width - x), h = Math.Min(p.Crop.Height, img.Height - y);
            img.Crop(new MagickGeometry((int)x, (int)y, w, h));
            img.ResetPage();
        }

        if (p.Resize.Width is > 0 and var rw && p.Resize.Height is > 0 and var rh)
        {
            img.FilterType = FilterType.Lanczos;
            img.Resize(new MagickGeometry(rw, rh) { IgnoreAspectRatio = true });
        }

        // Adjustments match the CSS filter spec so the preview equals the saved result.
        if (p.Brightness is { } b && b != 0)
        {
            float factor = (100 + b) / 100f;
            MapRgb(img, (r, g, bl) => (Clamp(r * factor), Clamp(g * factor), Clamp(bl * factor)));
        }
        if (p.Contrast is { } c && c != 0f)
        {
            float factor = (100f + c) / 100f;
            MapRgb(img, (r, g, bl) => (Clamp((r - 128f) * factor + 128f), Clamp((g - 128f) * factor + 128f), Clamp((bl - 128f) * factor + 128f)));
        }
        if (p.Blur is { } sigma && sigma > 0f) img.GaussianBlur(0, sigma);
        if (p.HueRotate is { } hue && hue != 0) HueRotate(img, hue);
        if (p.Saturation is { } s && Math.Abs(s - 1f) > float.Epsilon)
        {
            MapRgb(img, (r, g, bl) =>
            {
                float luma = 0.299f * r + 0.587f * g + 0.114f * bl;
                return (Clamp(luma + s * (r - luma)), Clamp(luma + s * (g - luma)), Clamp(luma + s * (bl - luma)));
            });
        }
        switch (p.Filter)
        {
            case "grayscale":
                MapRgb(img, (r, g, bl) =>
                {
                    byte l = (byte)Math.Clamp(0.2126f * r + 0.7152f * g + 0.0722f * bl, 0f, 255f);
                    return (l, l, l);
                });
                img.Alpha(AlphaOption.Off);
                img.ColorType = ColorType.Grayscale;
                break;
            case "invert":
                MapRgb(img, (r, g, bl) => ((byte)(255 - r), (byte)(255 - g), (byte)(255 - bl)));
                break;
            case "sepia":
                MapRgb(img, (r, g, bl) => (
                    (byte)Math.Min(r * 0.393f + g * 0.769f + bl * 0.189f, 255f),
                    (byte)Math.Min(r * 0.349f + g * 0.686f + bl * 0.168f, 255f),
                    (byte)Math.Min(r * 0.272f + g * 0.534f + bl * 0.131f, 255f)));
                break;
        }
        return img;
    }

    static byte Clamp(float v) => (byte)Math.Clamp(v, 0f, 255f);

    /// <summary>Apply a per-pixel RGB transform, keeping alpha.</summary>
    static void MapRgb(MagickImage img, Func<float, float, float, (byte, byte, byte)> map)
    {
        img.Depth = 8;
        if (img.ColorSpace != ColorSpace.sRGB) img.ColorSpace = ColorSpace.sRGB;
        bool alpha = img.HasAlpha;
        var channels = alpha ? "RGBA" : "RGB";
        int stride = alpha ? 4 : 3;
        using var pixels = img.GetPixels();
        var data = pixels.ToByteArray(channels)!;
        for (int i = 0; i + stride - 1 < data.Length; i += stride)
        {
            var (r, g, b) = map(data[i], data[i + 1], data[i + 2]);
            data[i] = r;
            data[i + 1] = g;
            data[i + 2] = b;
        }
        pixels.SetBytePixels(data);
    }

    /// <summary>image-rs huerotate matrix (CSS hue-rotate).</summary>
    static void HueRotate(MagickImage img, int degrees)
    {
        double angle = degrees * Math.PI / 180.0;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double[] m =
        [
            0.213 + cos * 0.787 - sin * 0.213, 0.715 - cos * 0.715 - sin * 0.715, 0.072 - cos * 0.072 + sin * 0.928,
            0.213 - cos * 0.213 + sin * 0.143, 0.715 + cos * 0.285 + sin * 0.140, 0.072 - cos * 0.072 - sin * 0.283,
            0.213 - cos * 0.213 - sin * 0.787, 0.715 - cos * 0.715 + sin * 0.715, 0.072 + cos * 0.928 + sin * 0.072,
        ];
        static byte C(double v) => (byte)Math.Clamp(v, 0.0, 255.0);
        MapRgb(img, (r, g, b) => (
            C(m[0] * r + m[1] * g + m[2] * b),
            C(m[3] * r + m[4] * g + m[5] * b),
            C(m[6] * r + m[7] * g + m[8] * b)));
    }

    /// <summary>Rotate by an arbitrary angle into an axis-aligned box with transparent corners (bilinear).</summary>
    static MagickImage RotateArbitrary(MagickImage src, float angleDeg)
    {
        float angle = angleDeg * MathF.PI / 180f;
        int sw = (int)src.Width, sh = (int)src.Height;
        byte[] s;
        using (var pixels = src.GetPixels())
        {
            src.Depth = 8;
            s = pixels.ToByteArray("RGBA")!;
        }
        float cosA = MathF.Cos(angle), sinA = MathF.Sin(angle);
        float absCos = MathF.Abs(cosA), absSin = MathF.Abs(sinA);
        int bw = (int)MathF.Ceiling(sw * absCos + sh * absSin);
        int bh = (int)MathF.Ceiling(sh * absCos + sw * absSin);
        var dst = new byte[bw * bh * 4];
        float dw = bw, dh = bh, fsw = sw, fsh = sh;
        Parallel.For(0, bh, y =>
        {
            for (int x = 0; x < bw; x++)
            {
                float dx = x - dw / 2f, dy = y - dh / 2f;
                float sx = dx * cosA + dy * sinA + fsw / 2f;
                float sy = -dx * sinA + dy * cosA + fsh / 2f;
                int o = (y * bw + x) * 4;
                if (sx < 0f || sy < 0f || sx > fsw - 1f || sy > fsh - 1f) continue;
                int x0 = (int)MathF.Floor(sx), y0 = (int)MathF.Floor(sy);
                int x1 = Math.Min(x0 + 1, sw - 1), y1 = Math.Min(y0 + 1, sh - 1);
                float fx = sx - x0, fy = sy - y0;
                int p00 = (y0 * sw + x0) * 4, p10 = (y0 * sw + x1) * 4, p01 = (y1 * sw + x0) * 4, p11 = (y1 * sw + x1) * 4;
                for (int i = 0; i < 4; i++)
                {
                    float top = s[p00 + i] * (1f - fx) + s[p10 + i] * fx;
                    float bottom = s[p01 + i] * (1f - fx) + s[p11 + i] * fx;
                    dst[o + i] = (byte)MathF.Round(top * (1f - fy) + bottom * fy, MidpointRounding.AwayFromZero);
                }
            }
        });
        var settings = new PixelReadSettings((uint)bw, (uint)bh, StorageType.Char, PixelMapping.RGBA);
        return new MagickImage(dst, settings);
    }

    /// <summary>Edit an image and save it to the destination, preserving metadata for JPEG/WebP.</summary>
    public static async Task<bool> EditImage(EditParams p)
    {
        MagickImage img;
        try { img = await GetEditedImage(p); }
        catch { return false; }
        using (img)
        {
            var format = p.OutputFormat switch { "png" => MagickFormat.Png, "webp" => MagickFormat.WebP, _ => MagickFormat.Jpeg };
            ExifProfile? exif = null;
            if (format is MagickFormat.Jpeg or MagickFormat.WebP)
            {
                try { exif = BuildOutputExif(p.SourceFilePath); } catch { exif = null; }
            }

            try
            {
                img.Strip();
                if (exif is not null) img.SetProfile(exif);
                img.Depth = 8;
                img.Format = format;
                if (format == MagickFormat.Jpeg)
                {
                    if (img.HasAlpha) img.Alpha(AlphaOption.Off);
                    img.Quality = p.Quality ?? 80;
                }
                else if (format == MagickFormat.WebP) img.Settings.SetDefine(MagickFormat.WebP, "lossless", "true");
                var bytes = img.ToByteArray();
                // Write via a temp file so an overwrite never leaves a truncated original.
                var temp = p.DestFilePath + $".lap-edit-{Guid.NewGuid():N}.tmp";
                await File.WriteAllBytesAsync(temp, bytes);
                File.Move(temp, p.DestFilePath, overwrite: true);
                return true;
            }
            catch { return false; }
        }
    }

    /// <summary>
    /// Copy source EXIF to the edit output without orientation, dimensions and thumbnail
    /// pointers. RAW sources carry over the essential photography and GPS tags.
    /// </summary>
    static ExifProfile? BuildOutputExif(string sourcePath)
    {
        ExifProfile? profile = null;
        bool isRaw = Utils.GetFileType(sourcePath) == 3;
        if (!isRaw)
        {
            try
            {
                using var src = new MagickImage();
                src.Ping(sourcePath);
                profile = src.GetExifProfile() as ExifProfile;
            }
            catch { }
        }
        if (profile is not null)
        {
            foreach (var tag in new ExifTag<ushort>[] { ImageMagick.ExifTag.Orientation })
                profile.RemoveValue(tag);
            profile.RemoveValue(ImageMagick.ExifTag.ImageWidth);
            profile.RemoveValue(ImageMagick.ExifTag.ImageLength);
            profile.RemoveValue(ImageMagick.ExifTag.PixelXDimension);
            profile.RemoveValue(ImageMagick.ExifTag.PixelYDimension);
            profile.RemoveValue(ImageMagick.ExifTag.JPEGInterchangeFormat);
            profile.RemoveValue(ImageMagick.ExifTag.JPEGInterchangeFormatLength);
            profile.RemoveThumbnail();
            return profile;
        }

        // Essential fields from our own parser (the RAW fallback path of the original).
        if (ExifReader.ReadPermissive(sourcePath) is not { } exif) return null;
        var output = new ExifProfile();
        string? Ascii(ExifTag tag) => ExifReader.GetField(exif, tag) is { } s && exif.GetFieldAny(tag)?.Value.Type == 2 ? s : null;
        Rational? Rat(ExifTag tag) => exif.GetFieldAny(tag)?.Value is { Type: 5, Rationals: [var r, ..] } ? r : null;
        if (Ascii(ExifTag.Make) is { } make) output.SetValue(ImageMagick.ExifTag.Make, make);
        if (Ascii(ExifTag.Model) is { } model) output.SetValue(ImageMagick.ExifTag.Model, model);
        if (Ascii(ExifTag.DateTimeOriginal) is { } dto) output.SetValue(ImageMagick.ExifTag.DateTimeOriginal, dto);
        if (Ascii(ExifTag.LensMake) is { } lensMake) output.SetValue(ImageMagick.ExifTag.LensMake, lensMake);
        if (Ascii(ExifTag.LensModel) is { } lensModel) output.SetValue(ImageMagick.ExifTag.LensModel, lensModel);
        if (Rat(ExifTag.ExposureTime) is { } et) output.SetValue(ImageMagick.ExifTag.ExposureTime, new ImageMagick.Rational(et.Num, et.Denom));
        if (Rat(ExifTag.FNumber) is { } fn) output.SetValue(ImageMagick.ExifTag.FNumber, new ImageMagick.Rational(fn.Num, fn.Denom));
        if (Rat(ExifTag.FocalLength) is { } fl) output.SetValue(ImageMagick.ExifTag.FocalLength, new ImageMagick.Rational(fl.Num, fl.Denom));
        if (exif.GetFieldAny(ExifTag.PhotographicSensitivity)?.Value.GetUInt(0) is { } iso)
            output.SetValue(ImageMagick.ExifTag.ISOSpeedRatings, [(ushort)Math.Min(iso, ushort.MaxValue)]);
        if (exif.GetFieldAny(ExifTag.GpsLatitude)?.Value is { Type: 5, Rationals.Length: 3 } lat
            && exif.GetFieldAny(ExifTag.GpsLongitude)?.Value is { Type: 5, Rationals.Length: 3 } lon)
        {
            output.SetValue(ImageMagick.ExifTag.GPSLatitude, lat.Rationals!.Select(r => new ImageMagick.Rational(r.Num, r.Denom)).ToArray());
            output.SetValue(ImageMagick.ExifTag.GPSLongitude, lon.Rationals!.Select(r => new ImageMagick.Rational(r.Num, r.Denom)).ToArray());
            if (exif.GetFieldAny(ExifTag.GpsLatitudeRef) is { } latRef) output.SetValue(ImageMagick.ExifTag.GPSLatitudeRef, ExifData.DisplayValue(latRef));
            if (exif.GetFieldAny(ExifTag.GpsLongitudeRef) is { } lonRef) output.SetValue(ImageMagick.ExifTag.GPSLongitudeRef, ExifData.DisplayValue(lonRef));
        }
        return output.Values.Any() ? output : null;
    }

    public static async Task<bool> CopyEditedImageToClipboard(EditParams p)
    {
        try
        {
            using var img = await GetEditedImage(p);
            return Clipboard.SetImagePng(EncodePng(img));
        }
        catch { return false; }
    }
}

/// <summary>Header-only dimension readers for common formats (the imagesize crate).</summary>
public static class HeaderSize
{
    public static bool TryRead(string path, out long width, out long height)
    {
        width = height = 0;
        byte[] h;
        try
        {
            using var f = File.OpenRead(path);
            h = new byte[Math.Min(f.Length, 64 * 1024)];
            f.ReadExactly(h);
            if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return Jpeg(f, out width, out height);
        }
        catch { return false; }

        if (h.Length >= 24 && h.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            width = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(16));
            height = BinaryPrimitives.ReadUInt32BigEndian(h.AsSpan(20));
            return true;
        }
        if (h.Length >= 10 && h[0] == 'G' && h[1] == 'I' && h[2] == 'F')
        {
            width = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(6));
            height = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(8));
            return true;
        }
        if (h.Length >= 26 && h[0] == 'B' && h[1] == 'M')
        {
            width = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(18)));
            height = Math.Abs(BinaryPrimitives.ReadInt32LittleEndian(h.AsSpan(22)));
            return true;
        }
        if (h.Length >= 30 && h.AsSpan(0, 4).SequenceEqual("RIFF"u8) && h.AsSpan(8, 4).SequenceEqual("WEBP"u8))
        {
            var chunk = System.Text.Encoding.ASCII.GetString(h, 12, 4);
            switch (chunk)
            {
                case "VP8X":
                    width = 1 + (h[24] | h[25] << 8 | h[26] << 16);
                    height = 1 + (h[27] | h[28] << 8 | h[29] << 16);
                    return true;
                case "VP8L":
                    uint bits = BinaryPrimitives.ReadUInt32LittleEndian(h.AsSpan(21));
                    width = (bits & 0x3FFF) + 1;
                    height = ((bits >> 14) & 0x3FFF) + 1;
                    return true;
                case "VP8 ":
                    width = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(26)) & 0x3FFF;
                    height = BinaryPrimitives.ReadUInt16LittleEndian(h.AsSpan(28)) & 0x3FFF;
                    return true;
            }
        }
        return false;
    }

    /// <summary>Walk JPEG markers to the first SOFn frame header.</summary>
    static bool Jpeg(FileStream f, out long width, out long height)
    {
        width = height = 0;
        f.Seek(2, SeekOrigin.Begin);
        var b = new byte[9];
        while (true)
        {
            int marker;
            do
            {
                marker = f.ReadByte();
                if (marker < 0) return false;
            } while (marker != 0xFF);
            do
            {
                marker = f.ReadByte();
                if (marker < 0) return false;
            } while (marker == 0xFF);
            if (marker is 0xD8 or 0x01 or >= 0xD0 and <= 0xD7) continue;
            if (marker is 0xD9 or 0xDA) return false;
            if (f.Read(b, 0, 2) < 2) return false;
            int len = b[0] << 8 | b[1];
            if (len < 2) return false;
            bool sof = marker is >= 0xC0 and <= 0xCF && marker is not (0xC4 or 0xC8 or 0xCC);
            if (sof)
            {
                if (f.Read(b, 0, 5) < 5) return false;
                height = b[1] << 8 | b[2];
                width = b[3] << 8 | b[4];
                return width > 0 && height > 0;
            }
            f.Seek(len - 2, SeekOrigin.Current);
        }
    }
}
