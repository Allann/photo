using System.Text;

namespace Photo.Library.Data;

public sealed partial class AFile
{
    static AFile New(FolderId folderId, string filePath, long fileType) => NewWithRawInfo(folderId, filePath, fileType, null);

    /// <summary>
    /// Re-read embedded metadata (EXIF, GPS, dimensions) of images in folders queued after an
    /// extraction fix. User data (favorite, rating, culling, comments, tags) is kept. Returns the
    /// number of files refreshed.
    /// </summary>
    public static int RefreshOutdatedMetadata(CancellationToken ct = default)
    {
        int refreshed = 0;
        foreach (var folderId in FolderScanState.FoldersQueuedBelow(FolderScanState.ExifMetadata, FolderScanState.ExifMetadataVersion))
        {
            if (ct.IsCancellationRequested) break;
            List<(FileId Id, string Path, ScanStamp ScanTime)> files;
            using (var conn = Database.Open())
            {
                files = conn.Query("""
                    SELECT a.id, b.path, a.name, COALESCE(a.last_scan_time, 0)
                    FROM afiles a JOIN afolders b ON b.id = a.folder_id
                    WHERE a.folder_id = ?1 AND a.file_type IN (1, 3)
                    """, r => (r.Id<FileId>(0), Utils.GetFilePath(r.S(1), r.S(2)), r.ScanN(3) ?? ScanStamp.Never), folderId);
            }
            foreach (var (id, path, scanTime) in files)
            {
                if (ct.IsCancellationRequested) return refreshed;
                if (!File.Exists(path)) continue;
                try
                {
                    UpdateFileInfo(id, path, scanTime);
                    refreshed++;
                }
                catch (Exception e) { Log.Error($"Metadata refresh failed for {path}: {e.Message}"); }
            }
            FolderScanState.MarkCompleted(folderId, FolderScanState.ExifMetadata, FolderScanState.ExifMetadataVersion);
        }
        return refreshed;
    }

    /// <summary>Read file metadata (EXIF, RAW, video) into a new, unsaved record.</summary>
    static AFile NewWithRawInfo(FolderId folderId, string filePath, long fileType, RawInfo? rawInfo)
    {
        if (fileType == 3 && rawInfo is null)
        {
            try { rawInfo = LibRaw.GetRawInfo(filePath); } catch { }
        }
        else if (fileType != 3) rawInfo = null;
        var info = FileInfoData.Create(filePath);

        long width = 0, height = 0;
        var duration = TimeSpan.Zero;
        DateTimeOffset? takenDate = null;
        string? eMake = null, eModel = null, eDateTime = null, eSoftware = null, eArtist = null, eCopyright = null,
            eDescription = null, eLensMake = null, eLensModel = null, eExposureBias = null, eExposureTime = null,
            eFNumber = null, eFocalLength = null, eIsoSpeed = null, eFlash = null;
        long? eOrientation = null;
        GeoPoint? gps = null;
        double? gpsAlt = null;
        string? contentIdentifier = null, mediaSubtype = null;
        long? motionPhotoOffset = null;

        // Pre-read the file header once for images.
        byte[]? header = fileType is 1 or 3 ? ExifReader.ReadPrefix(filePath, 128 * 1024) : null;

        if (fileType == 1 && Utils.AsciiLower(Utils.GetFileExtension(filePath) ?? "") is "heic" or "heif" or "hif" or "jpg" or "jpeg")
            contentIdentifier = header is null ? null : AppleSidecar.AppleContentIdentifierFromBytes(header);

        // Android Motion Photo: JPEG with an embedded MP4 after EOI. Zero records "checked,
        // not a Motion Photo"; NULL marks JPEGs indexed before Motion Photo support.
        if (fileType == 1 && ImageUtil.IsJpegPath(filePath))
        {
            motionPhotoOffset = 0;
            if (MotionPhoto.Detect(filePath) is { } offset)
            {
                mediaSubtype = "motion_photo";
                motionPhotoOffset = offset;
            }
        }

        switch (fileType)
        {
            case 1:
                (width, height) = ImageUtil.GetImageDimensions(filePath);
                break;
            case 2:
            {
                var vm = Video.GetVideoMetadata(filePath);
                width = vm.Width;
                height = vm.Height;
                duration = vm.Duration;
                eMake = vm.EMake;
                eModel = vm.EModel;
                eDateTime = vm.EDateTime;
                eSoftware = vm.ESoftware;
                gps = vm.GpsLocation;
                gpsAlt = vm.GpsAltitude;
                contentIdentifier = vm.ContentIdentifier;
                break;
            }
            case 3:
                (width, height) = rawInfo?.Dimensions is { Width: > 0, Height: > 0 } dims
                    ? dims
                    : ImageUtil.GetRawDimensions(filePath);
                break;
        }

        string? formatLabel = header is not null
            ? fileType == 3 ? "RAW" : Utils.DetectLabelFromHeader(header, fileType)
            : Utils.DetectFileFormatLabel(filePath, fileType);

        if (fileType is 1 or 3)
        {
            // Reuse the header when it contains EXIF; some JPEGs place EXIF after large APP segments.
            var exif = header is not null
                ? ExifReader.ReadFromBytesPermissive(header)
                  ?? (fileType == 1 && ImageUtil.IsJpegPath(filePath) ? ExifReader.ReadPermissive(filePath) : null)
                : ExifReader.ReadPermissive(filePath);

            eOrientation = exif?.GetFieldAny(ExifTag.Orientation)?.Value.GetUInt(0);
            if ((eOrientation is null || eOrientation == 1) && header is not null
                && ExifReader.ScanOrientationBinary(header) is { } bo)
                eOrientation = bo;
            eOrientation ??= 1;

            if (exif?.GetField(ExifTag.Flash)?.Value.GetUInt(0) is { } flash)
                eFlash = (flash & 1) == 1 ? "Fired" : "Not fired";

            (gps, gpsAlt) = ExtractGpsData(exif);

            takenDate = (ExifReader.GetField(exif, ExifTag.DateTimeOriginal) is { } dto ? Utils.MetaDateToTimestamp(dto) : null)
                        ?? info.Modified;

            eMake = ExifReader.GetField(exif, ExifTag.Make);
            eModel = ExifReader.GetField(exif, ExifTag.Model);
            eDateTime = ExifReader.GetField(exif, ExifTag.DateTimeOriginal);
            eSoftware = ExifReader.GetField(exif, ExifTag.Software);
            eArtist = ExifReader.GetField(exif, ExifTag.Artist);
            eCopyright = ExifReader.GetField(exif, ExifTag.Copyright);
            eDescription = ExifReader.GetField(exif, ExifTag.ImageDescription);
            eLensMake = ExifReader.GetField(exif, ExifTag.LensMake);
            eLensModel = ExifReader.GetField(exif, ExifTag.LensModel);
            eExposureBias = ExifReader.GetField(exif, ExifTag.ExposureBiasValue);
            eExposureTime = ExifReader.GetField(exif, ExifTag.ExposureTime);
            eFNumber = ExifReader.GetField(exif, ExifTag.FNumber);
            eFocalLength = ExifReader.GetField(exif, ExifTag.FocalLength);
            eIsoSpeed = ExifReader.GetField(exif, ExifTag.PhotographicSensitivity);

            // Only use the secondary reader when none of the capture settings were found, so a
            // record never combines partial values from two parsers.
            if (ImageUtil.IsJpegPath(filePath) && eExposureTime is null && eFNumber is null && eFocalLength is null && eIsoSpeed is null)
            {
                var cs = ImageUtil.ReadCaptureSettingsWithLittleExif(filePath);
                eExposureTime ??= cs.ExposureTime;
                eFNumber ??= cs.FNumber;
                eFocalLength ??= cs.FocalLength;
                eIsoSpeed ??= cs.IsoSpeed;
            }

            if (eLensMake is null && eLensModel is not null) eLensMake = Lens.InferLensMake(eLensModel);

            // For RAW files, LibRaw metadata fills anything EXIF did not provide.
            if (fileType == 3 && rawInfo?.Meta is { } meta)
            {
                eMake ??= meta.Make;
                eModel ??= meta.Model;
                eSoftware ??= meta.Software;
                eArtist ??= meta.Artist;
                eDescription ??= meta.Description;
                eIsoSpeed ??= meta.IsoSpeed;
                eExposureTime ??= meta.Shutter;
                eFNumber ??= meta.Aperture;
                eFocalLength ??= meta.FocalLen;
                eFlash ??= meta.FlashUsed;
                eLensMake ??= meta.LensMake;
                eLensModel ??= meta.LensModel;
                if (takenDate == info.Modified && meta.Timestamp is { } ts) takenDate = ts;
            }

            // Binary string fallback for files whose EXIF structure could not be parsed.
            if ((eMake is null || eModel is null || eDateTime is null || eSoftware is null || eLensMake is null || eLensModel is null)
                && header is not null)
            {
                int? tiffBase = FindTiffBase(header);
                eMake ??= ScrapeAsciiFromTag(header, tiffBase, 0x010f);
                eModel ??= ScrapeAsciiFromTag(header, tiffBase, 0x0110);
                eDateTime ??= ScrapeAsciiFromTag(header, tiffBase, 0x9003) ?? ScrapeAsciiFromTag(header, tiffBase, 0x0132);
                eSoftware ??= ScrapeAsciiFromTag(header, tiffBase, 0x0131);
                eLensModel ??= ScrapeAsciiFromTag(header, tiffBase, 0xa434);
                eLensMake ??= ScrapeAsciiFromTag(header, tiffBase, 0xa433);
                // Extra orientation fallback for Sony MakerNotes (tag 0x2000). Only for Sony files:
                // other makers' MakerNotes also contain 0x2000 entries (e.g. Canon CR2), which yielded bogus values.
                if ((eOrientation is null || eOrientation == 1) && eMake?.StartsWith("SONY", StringComparison.OrdinalIgnoreCase) == true
                    && ScrapeU16FromTag(header, 0x2000) is { } so && so is >= 1 and <= 8)
                    eOrientation = so;
            }

            if (eLensMake is null && eLensModel is not null) eLensMake = Lens.InferLensMake(eLensModel);
            takenDate = CaptureDateWithFallback(takenDate, info.Modified, eDateTime);
        }
        else if (fileType == 2)
        {
            takenDate = (eDateTime is not null ? Utils.MetaDateToTimestamp(eDateTime) : null) ?? info.Modified;
        }

        string? geoName = null, geoAdmin1 = null, geoAdmin2 = null, geoCc = null;
        if (gps is { } position && Geocoder.Instance.Search(position) is { } geo)
        {
            geoName = geo.Name;
            geoAdmin1 = geo.Admin1;
            geoAdmin2 = geo.Admin2;
            geoCc = geo.Cc;
        }

        // RAW and TIFF dimensions already match their decoder output; HEIC is decoded rotated.
        bool swap = fileType != 3 && !ImageUtil.IsHeicPath(filePath) && !LibRaw.IsTiffPath(filePath) && eOrientation > 4;

        return new AFile
        {
            FolderId = folderId,
            Name = info.FileName,
            NamePinyin = Utils.NaturalSortKey(info.FileName.ToLowerInvariant()),
            Size = info.FileSize,
            FileType = fileType,
            FormatLabel = formatLabel,
            CreatedAt = info.Created,
            ModifiedAt = info.Modified,
            Inode = info.Inode,
            TakenDate = takenDate,
            Width = swap ? height : width,
            Height = swap ? width : height,
            Duration = duration,
            Rating = 0,
            CullingFlag = 0,
            Comments = AiPng.ExtractComment(filePath),
            HasTags = false,
            HasFaces = 0,
            EMake = eMake,
            EModel = eModel,
            EDateTime = eDateTime,
            ESoftware = eSoftware,
            EArtist = eArtist,
            ECopyright = eCopyright,
            EDescription = eDescription,
            ELensMake = eLensMake,
            ELensModel = eLensModel,
            EExposureBias = eExposureBias,
            EExposureTime = eExposureTime,
            EFNumber = eFNumber,
            EFocalLength = eFocalLength,
            EIsoSpeed = eIsoSpeed,
            EFlash = eFlash,
            EOrientation = eOrientation,
            GpsLocation = gps,
            GpsAltitude = gpsAlt,
            GeoName = geoName,
            GeoAdmin1 = geoAdmin1,
            GeoAdmin2 = geoAdmin2,
            GeoCc = geoCc,
            LastScanTime = null,
            ContentIdentifier = contentIdentifier,
            MediaSubtype = mediaSubtype,
            MotionPhotoOffset = motionPhotoOffset,
            AlbumVisible = true,
        };
    }

    static DateTimeOffset? CaptureDateWithFallback(DateTimeOffset? taken, DateTimeOffset? modified, string? date) =>
        taken == modified ? (date is not null ? Utils.MetaDateToTimestamp(date) : null) ?? taken : taken;

    /// <summary>
    /// The capture timestamp Lap would index for a file, read before import so date-organized
    /// imports match what is shown after indexing.
    /// </summary>
    public static DateTimeOffset CaptureTimestampWithRawInfo(string filePath, long fileType, RawInfo? rawInfo)
    {
        DateTimeOffset? modified = Utils.GetModifiedTimestamp(filePath);
        DateTimeOffset? taken;
        if (fileType == 2)
        {
            var dt = Video.GetVideoMetadata(filePath).EDateTime;
            taken = (dt is not null ? Utils.MetaDateToTimestamp(dt) : null) ?? modified;
        }
        else if (fileType is 1 or 3)
        {
            var header = ExifReader.ReadPrefix(filePath, 128 * 1024);
            var exif = header is not null
                ? ExifReader.ReadFromBytesPermissive(header)
                  ?? (fileType == 1 && ImageUtil.IsJpegPath(filePath) ? ExifReader.ReadPermissive(filePath) : null)
                : ExifReader.ReadPermissive(filePath);
            var date = ExifReader.GetField(exif, ExifTag.DateTimeOriginal);
            taken = (date is not null ? Utils.MetaDateToTimestamp(date) : null) ?? modified;
            if (fileType == 3 && taken == modified)
            {
                DateTimeOffset? ts = rawInfo is not null ? rawInfo.Meta.Timestamp : SafeRawTimestamp(filePath);
                taken = ts ?? taken;
            }
            if (date is null && header is not null)
            {
                int? tiffBase = FindTiffBase(header);
                date = ScrapeAsciiFromTag(header, tiffBase, 0x9003) ?? ScrapeAsciiFromTag(header, tiffBase, 0x0132);
            }
            taken = CaptureDateWithFallback(taken, modified, date);
        }
        else taken = modified;
        return taken ?? throw new PhotoLibraryException($"Could not read a date from: {filePath}");
    }

    static DateTimeOffset? SafeRawTimestamp(string path)
    {
        try { return LibRaw.GetRawMeta(path).Timestamp; } catch { return null; }
    }

    static (GeoPoint? Position, double? Altitude) ExtractGpsData(ExifData? exif)
    {
        if (exif is null) return (null, null);
        var latVal = exif.GetFieldAny(ExifTag.GpsLatitude)?.Value;
        var latRef = exif.GetFieldAny(ExifTag.GpsLatitudeRef) is { } lr ? ExifData.DisplayValue(lr) : null;
        var lonVal = exif.GetFieldAny(ExifTag.GpsLongitude)?.Value;
        var lonRef = exif.GetFieldAny(ExifTag.GpsLongitudeRef) is { } lo ? ExifData.DisplayValue(lo) : null;

        GeoPoint? position = null;
        if (latRef is not null && lonRef is not null && Rationals(latVal) is { } latDms && Rationals(lonVal) is { } lonDms)
            position = GeoPoint.TryCreate(DmsToDecimal(latDms, latRef, 90), DmsToDecimal(lonDms, lonRef, 180));
        double? alt = null;
        if (Rationals(exif.GetFieldAny(ExifTag.GpsAltitude)?.Value) is [var a, ..] && double.IsFinite(a))
        {
            // GPSAltitudeRef 1 = below sea level.
            bool below = exif.GetFieldAny(ExifTag.GpsAltitudeRef)?.Value.GetUInt(0) == 1;
            alt = below ? -Math.Abs(a) : a;
        }
        return (position, alt);
    }

    /// <summary>
    /// Rational components as doubles. Accepts SRATIONAL too (some phones write signed GPS values)
    /// and treats a zero denominator as 0 (writers use 0/0 for "no seconds").
    /// </summary>
    static double[]? Rationals(ExifValue? v) => v?.Type switch
    {
        5 => v.Rationals!.Select(r => r.Denom == 0 ? 0 : (double)r.Num / r.Denom).ToArray(),
        10 => v.SRationals!.Select(r => r.Denom == 0 ? 0 : (double)r.Num / r.Denom).ToArray(),
        _ => null,
    };

    /// <summary>Degrees/minutes/seconds to decimal degrees; null when out of range.</summary>
    static double? DmsToDecimal(double[] dms, string reference, double limit)
    {
        if (dms.Length == 0) return null;
        double dec = Math.Abs(dms[0]) + (dms.Length > 1 ? Math.Abs(dms[1]) / 60.0 : 0) + (dms.Length > 2 ? Math.Abs(dms[2]) / 3600.0 : 0);
        if (!double.IsFinite(dec) || dec > limit) return null;
        var r = reference.Trim().ToUpperInvariant();
        if (r.StartsWith('S') || r.StartsWith('W')) dec = -dec;
        return dec;
    }

    static int? FindTiffBase(byte[] data)
    {
        for (int i = 0; i + 4 <= data.Length; i++)
        {
            if ((data[i] == 'I' && data[i + 1] == 'I' && data[i + 2] == 0x2a && data[i + 3] == 0)
                || (data[i] == 'M' && data[i + 1] == 'M' && data[i + 2] == 0 && data[i + 3] == 0x2a))
                return i;
        }
        return null;
    }

    static int FindEntry(byte[] data, byte[] target)
    {
        // windows(12).position(|w| w.starts_with(target))
        for (int i = 0; i + 12 <= data.Length; i++)
            if (data.AsSpan(i, 4).SequenceEqual(target)) return i;
        return -1;
    }

    static string? ScrapeAsciiFromTag(byte[] data, int? tiffBase, ushort tagId)
    {
        if (tiffBase is not { } tb) return null;
        byte[] le = [(byte)(tagId & 0xFF), (byte)(tagId >> 8), 0x02, 0x00];
        byte[] be = [(byte)(tagId >> 8), (byte)(tagId & 0xFF), 0x00, 0x02];
        foreach (var (isLe, target) in new[] { (true, le), (false, be) })
        {
            int pos = FindEntry(data, target);
            if (pos < 0) continue;
            uint count = isLe ? BitConverter.ToUInt32(data, pos + 4) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 4));
            if (count is <= 1 or >= 256) continue;
            long start = isLe ? BitConverter.ToUInt32(data, pos + 8) : System.Buffers.Binary.BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(pos + 8));
            start = count <= 4 ? pos + 8 : start + tb;
            if (start + count > data.Length) continue;
            var bytes = data.AsSpan((int)start, (int)count - 1);
            var s = Encoding.UTF8.GetString(bytes).Trim().Trim('\0').Trim();
            if (s.Length > 0 && s.All(c => (c > ' ' && c <= '~') || char.IsWhiteSpace(c))) return s;
        }
        return null;
    }

    /// <summary>Scrape U16 values (like Orientation) from raw bytes.</summary>
    static ushort? ScrapeU16FromTag(byte[] data, ushort tagId)
    {
        byte[] le = [(byte)(tagId & 0xFF), (byte)(tagId >> 8), 0x03, 0x00];
        byte[] be = [(byte)(tagId >> 8), (byte)(tagId & 0xFF), 0x00, 0x03];
        foreach (var (isLe, target) in new[] { (true, le), (false, be) })
        {
            int pos = FindEntry(data, target);
            if (pos < 0) continue;
            return isLe ? BitConverter.ToUInt16(data, pos + 8) : System.Buffers.Binary.BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(pos + 8));
        }
        return null;
    }
}
