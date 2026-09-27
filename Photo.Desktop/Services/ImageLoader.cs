using Avalonia.Media.Imaging;
using Photo.Desktop.Models;

namespace Photo.Desktop.Services;

/// <summary>A decoded full-size image plus the EXIF orientation still to apply when drawing.</summary>
public sealed record LoadedImage(Bitmap Bitmap, int Orientation);

/// <summary>
/// Loads full-resolution images for the viewers (the web host's /preview endpoint, in process).
/// Formats Skia cannot decode (TIFF, HEIC, AVIF, …) go through the backend's Magick/LibRaw paths.
/// A small LRU keeps the current and prefetched neighbours decoded.
/// </summary>
public sealed class ImageLoader
{
    public static ImageLoader Instance { get; } = new();
    const int CacheSize = 6;

    readonly object _lock = new();
    readonly LinkedList<(string Key, Task<LoadedImage?> Task)> _cache = new();

    static string Key(string path, DateTimeOffset? version, bool embedded) => $"{path}|{version?.ToUnixTimeSeconds()}|{embedded}";

    public Task<LoadedImage?> Load(FileItem file) => Load(file.FilePath, file.File.ModifiedAt, file.File.FileType ?? 0);

    public Task<LoadedImage?> Load(string? path, DateTimeOffset? version, long fileType)
    {
        if (string.IsNullOrEmpty(path)) return Task.FromResult<LoadedImage?>(null);
        bool embedded = UiSettings.Instance.Settings.RawThumbnailSource == "embedded";
        var key = Key(path, version, embedded);
        lock (_lock)
        {
            for (var node = _cache.First; node is not null; node = node.Next)
            {
                if (node.Value.Key != key) continue;
                _cache.Remove(node);
                _cache.AddFirst(node);
                return node.Value.Task;
            }
            var task = Task.Run(() => Decode(path, embedded));
            _cache.AddFirst((key, task));
            while (_cache.Count > CacheSize) _cache.RemoveLast();
            return task;
        }
    }

    /// <summary>Warm the cache for the next file (nextFilePath prefetch).</summary>
    public void Prefetch(FileItem? file)
    {
        if (file is { IsImage: true }) _ = Load(file);
    }

    public void Invalidate(string path)
    {
        lock (_lock)
        {
            for (var node = _cache.First; node is not null;)
            {
                var next = node.Next;
                if (node.Value.Key.StartsWith(path + "|", StringComparison.Ordinal)) _cache.Remove(node);
                node = next;
            }
        }
    }

    static async Task<LoadedImage?> Decode(string path, bool embedded)
    {
        byte[] data;
        try { data = await ImageUtil.GetFileImageBytesCached(path, embedded); }
        catch (Exception e)
        {
            Log.Error($"Failed to load image {path}: {e.Message}");
            return null;
        }
        if (TryDecode(data) is { } bitmap) return new LoadedImage(bitmap, JpegOrientation(data));
        // Not decodable by Skia: let the backend render an oriented JPEG.
        try
        {
            var jpeg = ImageUtil.GetImageThumbnail(path, ExifReader.GetImageOrientation(path), 4096);
            if (jpeg is not null && TryDecode(jpeg) is { } converted) return new LoadedImage(converted, 1);
        }
        catch (Exception e) { Log.Error($"Failed to convert image {path}: {e.Message}"); }
        return null;
    }

    static Bitmap? TryDecode(byte[] data)
    {
        try
        {
            using var ms = new MemoryStream(data);
            return new Bitmap(ms);
        }
        catch { return null; }
    }

    /// <summary>EXIF orientation (1–8) from a JPEG's APP1 segment; browsers apply it automatically, Skia does not.</summary>
    public static int JpegOrientation(ReadOnlySpan<byte> d)
    {
        if (d.Length < 4 || d[0] != 0xFF || d[1] != 0xD8) return 1;
        int i = 2;
        while (i + 4 < d.Length && d[i] == 0xFF)
        {
            byte marker = d[i + 1];
            int length = (d[i + 2] << 8) | d[i + 3];
            if (marker == 0xDA || length < 2) break;
            if (marker == 0xE1 && i + 10 < d.Length && d.Slice(i + 4, 6).SequenceEqual("Exif\0\0"u8))
                return TiffOrientation(d.Slice(i + 10, Math.Min(length - 8, d.Length - i - 10)));
            i += 2 + length;
        }
        return 1;
    }

    static int TiffOrientation(ReadOnlySpan<byte> t)
    {
        if (t.Length < 8) return 1;
        bool le = t[0] == 'I';
        int ifd = U32(t, 4, le);
        int count = U16(t, ifd, le);
        for (int n = 0; n < count; n++)
        {
            int entry = ifd + 2 + n * 12;
            if (entry + 12 > t.Length) break;
            if (U16(t, entry, le) == 0x0112)
            {
                int value = U16(t, entry + 8, le);
                return value is >= 1 and <= 8 ? value : 1;
            }
        }
        return 1;
    }

    static int U16(ReadOnlySpan<byte> t, int o, bool le) =>
        o < 0 || o + 2 > t.Length ? 0 : le ? t[o] | (t[o + 1] << 8) : (t[o] << 8) | t[o + 1];

    static int U32(ReadOnlySpan<byte> t, int o, bool le) =>
        o < 0 || o + 4 > t.Length ? 0 : le ? t[o] | (t[o + 1] << 8) | (t[o + 2] << 16) | (t[o + 3] << 24) : (t[o] << 24) | (t[o + 1] << 16) | (t[o + 2] << 8) | t[o + 3];
}
