using System.Text;

namespace Photo.Library.Media;

/// <summary>
/// Android Motion Photo detection: a JPEG followed by an embedded MP4. Detection is
/// byte-level and vendor-agnostic (XMP item length, Samsung marker, trailing ftyp box).
/// </summary>
public static class MotionPhoto
{
    const long MinFileSize = 64 * 1024;
    const long MinVideoSize = 1024;
    const int XmpHeaderReadSize = 1024 * 1024;
    static readonly byte[] MotionPhotoDataMarker = "MotionPhoto_Data"u8.ToArray();

    static bool IsMp4Brand(ReadOnlySpan<byte> b) =>
        b.SequenceEqual("isom"u8) || b.SequenceEqual("iso2"u8) || b.SequenceEqual("avc1"u8) || b.SequenceEqual("mp41"u8)
        || b.SequenceEqual("mp42"u8) || b.SequenceEqual("iso4"u8) || b.SequenceEqual("iso5"u8) || b.SequenceEqual("iso6"u8)
        || b.SequenceEqual("M4V "u8) || b.SequenceEqual("M4VH"u8) || b.SequenceEqual("MSNV"u8) || b.SequenceEqual("dash"u8)
        || b.SequenceEqual("3gp4"u8) || b.SequenceEqual("3gp5"u8);

    /// <summary>Byte offset where the embedded MP4 begins, or null if not a motion photo.</summary>
    public static long? Detect(string path)
    {
        try
        {
            long size = new FileInfo(path).Length;
            if (size < MinFileSize) return null;

            // Fast reject: a plain JPEG ends with EOI (FF D9).
            using (var f = File.OpenRead(path))
            {
                f.Seek(-2, SeekOrigin.End);
                Span<byte> tail = stackalloc byte[2];
                f.ReadExactly(tail);
                if (tail[0] == 0xFF && tail[1] == 0xD9) return null;
            }

            // XMP (the authoritative offset) sits near the start of the file.
            var header = ReadPrefix(path, XmpHeaderReadSize);
            if (header is not null && FindXmpVideoOffset(header, size) is { } xmpOffset
                && IsMp4AtOffset(path, xmpOffset) && size - xmpOffset >= MinVideoSize)
                return xmpOffset;

            // Fallback: full scan for the Samsung marker / trailing ftyp box.
            var data = File.ReadAllBytes(path);
            if (FindVideoOffset(data) is not { } offset) return null;
            return size - offset < MinVideoSize ? null : offset;
        }
        catch { return null; }
    }

    static byte[]? ReadPrefix(string path, int max)
    {
        using var f = File.OpenRead(path);
        var buf = new byte[max];
        int n = f.ReadAtLeast(buf, max, throwOnEndOfStream: false);
        Array.Resize(ref buf, n);
        return buf;
    }

    /// <summary>True if <paramref name="offset"/> points at a valid MP4 ftyp box.</summary>
    public static bool IsMp4AtOffset(string path, long offset)
    {
        try
        {
            using var f = File.OpenRead(path);
            if (offset < 0 || offset > f.Length) return false;
            f.Seek(offset, SeekOrigin.Begin);
            var buf = new byte[12];
            if (f.ReadAtLeast(buf, 12, throwOnEndOfStream: false) < 12) return false;
            uint boxSize = (uint)(buf[0] << 24 | buf[1] << 16 | buf[2] << 8 | buf[3]);
            return boxSize >= 16 && buf.AsSpan(4, 4).SequenceEqual("ftyp"u8) && IsMp4Brand(buf.AsSpan(8, 4));
        }
        catch { return false; }
    }

    internal static long? FindVideoOffset(byte[] data)
    {
        // The XMP item length is authoritative and avoids mistaking a later ftyp inside the MP4.
        if (FindXmpVideoOffset(data, data.Length) is { } xmp && IsMp4At(data, xmp)) return xmp;

        // Samsung: the last MotionPhoto_Data marker, then the ftyp box after it.
        int marker = data.AsSpan().LastIndexOf(MotionPhotoDataMarker);
        if (marker >= 0)
        {
            int start = marker + MotionPhotoDataMarker.Length;
            int end = Math.Min(start + 64 * 1024, data.Length);
            if (FindFtypInRange(data, start, end) is { } ftyp) return ftyp;
        }

        // Google / cross-vendor: the last MP4 ftyp box in the file.
        return FindLastFtyp(data, 0);
    }

    internal static long? FindXmpVideoOffset(byte[] data, long fileSize)
    {
        // Current Container XMP: the MotionPhoto item's length counts bytes at the end of the file.
        var needle = "MotionPhoto"u8;
        int searchFrom = 0;
        while (searchFrom < data.Length)
        {
            int rel = data.AsSpan(searchFrom).IndexOf(needle);
            if (rel < 0) break;
            int pos = searchFrom + rel;
            searchFrom = pos + needle.Length;
            if (EnclosingTag(data, pos) is not { } tag) continue;
            if ((XmpAttributeU64(tag, "ItemLength") ?? XmpAttributeU64(tag, "Item:Length")) is { } length)
                return fileSize - (long)length < 0 ? null : fileSize - (long)length;
        }

        // Legacy MicroVideoOffset has the same end-relative semantics.
        int namePos = data.AsSpan().IndexOf("MicroVideoOffset"u8);
        if (namePos < 0) return null;
        if (QuotedU64At(data, namePos + "MicroVideoOffset".Length) is not { } offset) return null;
        return fileSize - (long)offset < 0 ? null : fileSize - (long)offset;
    }

    /// <summary>The XML tag enclosing pos, bounded to 4 KiB each way.</summary>
    static string? EnclosingTag(byte[] data, int pos)
    {
        int start = Math.Max(pos - 4 * 1024, 0);
        int tagStart = data.AsSpan(start, pos - start).LastIndexOf((byte)'<');
        if (tagStart < 0) return null;
        tagStart += start;
        int end = Math.Min(pos + 4 * 1024, data.Length);
        int tagEnd = data.AsSpan(pos, end - pos).IndexOf((byte)'>');
        if (tagEnd < 0) return null;
        tagEnd += pos;
        try
        {
            var decoder = new UTF8Encoding(false, throwOnInvalidBytes: true);
            return decoder.GetString(data, tagStart, tagEnd - tagStart + 1);
        }
        catch { return null; }
    }

    static ulong? XmpAttributeU64(string tag, string attribute)
    {
        int idx = tag.IndexOf(attribute, StringComparison.Ordinal);
        if (idx < 0) return null;
        var bytes = Encoding.UTF8.GetBytes(tag);
        int byteIdx = Encoding.UTF8.GetByteCount(tag.AsSpan(0, idx)) + Encoding.UTF8.GetByteCount(attribute);
        return QuotedU64At(bytes, byteIdx);
    }

    /// <summary>Parse = "123" / ='123' (whitespace tolerated) after an attribute name.</summary>
    static ulong? QuotedU64At(byte[] data, int start)
    {
        int i = start;
        while (i < data.Length && IsAsciiWhitespace(data[i])) i++;
        if (i >= data.Length || data[i] != '=') return null;
        i++;
        while (i < data.Length && IsAsciiWhitespace(data[i])) i++;
        if (i >= data.Length) return null;
        byte quote = data[i];
        if (quote != '"' && quote != '\'') return null;
        i++;
        int valueStart = i;
        while (i < data.Length && data[i] != quote)
        {
            if (data[i] is < (byte)'0' or > (byte)'9') return null;
            i++;
        }
        if (i == valueStart) return null;
        return ulong.TryParse(Encoding.ASCII.GetString(data, valueStart, i - valueStart), out var v) ? v : null;
    }

    static bool IsAsciiWhitespace(byte b) => b is (byte)' ' or (byte)'\t' or (byte)'\n' or 0x0C or (byte)'\r';

    static bool IsMp4At(byte[] data, long offset) => offset + 4 <= int.MaxValue && IsValidFtypBox(data, (int)offset + 4);

    static bool HasJpegEoiBefore(byte[] data, int offset)
    {
        int limit = Math.Min(offset, data.Length);
        for (int i = 0; i + 1 < limit; i++)
            if (data[i] == 0xFF && data[i + 1] == 0xD9) return true;
        return false;
    }

    static long? FindFtypInRange(byte[] data, int start, int end)
    {
        end = Math.Min(end, data.Length);
        for (int i = start; i + 8 <= end; i++)
            if (IsValidFtypBox(data, i) && HasJpegEoiBefore(data, i - 4)) return i - 4;
        return null;
    }

    static long? FindLastFtyp(byte[] data, int start)
    {
        long? last = null;
        int i = start;
        while (i + 8 <= data.Length)
        {
            if (IsValidFtypBox(data, i) && HasJpegEoiBefore(data, i - 4))
            {
                last = i - 4;
                i += 8;
                continue;
            }
            i++;
        }
        return last;
    }

    static bool IsValidFtypBox(byte[] data, int ftypPos)
    {
        if (ftypPos < 4 || ftypPos + 8 > data.Length || !data.AsSpan(ftypPos, 4).SequenceEqual("ftyp"u8)) return false;
        int boxStart = ftypPos - 4;
        long boxSize = (uint)(data[boxStart] << 24 | data[boxStart + 1] << 16 | data[boxStart + 2] << 8 | data[boxStart + 3]);
        return boxSize >= 16 && boxStart + boxSize <= data.Length && IsMp4Brand(data.AsSpan(ftypPos + 4, 4));
    }
}
