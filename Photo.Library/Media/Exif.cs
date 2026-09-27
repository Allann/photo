using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Photo.Library.Media;

public enum ExifContext { Tiff, Exif, Gps, Interop }

/// <summary>A tag identified by its context and number, like kamadak-exif's Tag.</summary>
public readonly record struct ExifTag(ExifContext Context, ushort Number)
{
    public static readonly ExifTag ImageWidth = new(ExifContext.Tiff, 0x100);
    public static readonly ExifTag ImageLength = new(ExifContext.Tiff, 0x101);
    public static readonly ExifTag ImageDescription = new(ExifContext.Tiff, 0x10e);
    public static readonly ExifTag Make = new(ExifContext.Tiff, 0x10f);
    public static readonly ExifTag Model = new(ExifContext.Tiff, 0x110);
    public static readonly ExifTag Orientation = new(ExifContext.Tiff, 0x112);
    public static readonly ExifTag Software = new(ExifContext.Tiff, 0x131);
    public static readonly ExifTag Artist = new(ExifContext.Tiff, 0x13b);
    public static readonly ExifTag JpegInterchangeFormat = new(ExifContext.Tiff, 0x201);
    public static readonly ExifTag JpegInterchangeFormatLength = new(ExifContext.Tiff, 0x202);
    public static readonly ExifTag Copyright = new(ExifContext.Tiff, 0x8298);
    public static readonly ExifTag ExifIfdPointer = new(ExifContext.Tiff, 0x8769);
    public static readonly ExifTag GpsInfoIfdPointer = new(ExifContext.Tiff, 0x8825);
    public static readonly ExifTag ExposureTime = new(ExifContext.Exif, 0x829a);
    public static readonly ExifTag FNumber = new(ExifContext.Exif, 0x829d);
    public static readonly ExifTag PhotographicSensitivity = new(ExifContext.Exif, 0x8827);
    public static readonly ExifTag DateTimeOriginal = new(ExifContext.Exif, 0x9003);
    public static readonly ExifTag ExposureBiasValue = new(ExifContext.Exif, 0x9204);
    public static readonly ExifTag Flash = new(ExifContext.Exif, 0x9209);
    public static readonly ExifTag FocalLength = new(ExifContext.Exif, 0x920a);
    public static readonly ExifTag PixelXDimension = new(ExifContext.Exif, 0xa002);
    public static readonly ExifTag PixelYDimension = new(ExifContext.Exif, 0xa003);
    public static readonly ExifTag InteropIfdPointer = new(ExifContext.Exif, 0xa005);
    public static readonly ExifTag LensMake = new(ExifContext.Exif, 0xa433);
    public static readonly ExifTag LensModel = new(ExifContext.Exif, 0xa434);
    public static readonly ExifTag GpsLatitudeRef = new(ExifContext.Gps, 0x1);
    public static readonly ExifTag GpsLatitude = new(ExifContext.Gps, 0x2);
    public static readonly ExifTag GpsLongitudeRef = new(ExifContext.Gps, 0x3);
    public static readonly ExifTag GpsLongitude = new(ExifContext.Gps, 0x4);
    public static readonly ExifTag GpsAltitudeRef = new(ExifContext.Gps, 0x5);
    public static readonly ExifTag GpsAltitude = new(ExifContext.Gps, 0x6);
}

public readonly record struct Rational(uint Num, uint Denom)
{
    public double ToF64() => (double)Num / Denom;
}

public readonly record struct SRational(int Num, int Denom)
{
    public double ToF64() => (double)Num / Denom;
}

/// <summary>An EXIF value with its TIFF type (1..12) and decoded payload.</summary>
public sealed class ExifValue
{
    public ushort Type;
    public uint Count;
    public byte[]? Bytes;              // BYTE, SBYTE (as bytes), UNDEFINED
    public List<byte[]>? Ascii;        // ASCII split at NUL
    public ushort[]? Shorts;
    public uint[]? Longs;
    public Rational[]? Rationals;
    public short[]? SShorts;
    public int[]? SLongs;
    public SRational[]? SRationals;
    public float[]? Floats;
    public double[]? Doubles;
    public uint UnknownOffset;

    public uint? GetUInt(int index) => Type switch
    {
        1 when Bytes!.Length > index => Bytes[index],
        3 when Shorts!.Length > index => Shorts[index],
        4 when Longs!.Length > index => Longs[index],
        _ => null,
    };
}

public sealed class ExifField(ExifTag tag, int ifd, ExifValue value)
{
    public ExifTag Tag { get; } = tag;
    /// <summary>0 = primary image, 1 = thumbnail, ...</summary>
    public int Ifd { get; } = ifd;
    public ExifValue Value { get; } = value;
}

/// <summary>
/// Parsed EXIF (TIFF structure) data. Behaves like kamadak-exif with continue_on_error:
/// malformed entries and child IFDs are skipped and partial results are kept.
/// </summary>
public sealed class ExifData
{
    public byte[] Buf { get; }
    public bool LittleEndian { get; private set; }
    public List<ExifField> Fields { get; } = [];
    readonly Dictionary<(int, ExifTag), ExifField> _map = [];

    ExifData(byte[] buf) => Buf = buf;

    public ExifField? GetField(ExifTag tag, int ifd = 0) => _map.GetValueOrDefault((ifd, tag));

    /// <summary>get_field(tag, PRIMARY) falling back to the first field with that tag in any IFD.</summary>
    public ExifField? GetFieldAny(ExifTag tag) => GetField(tag) ?? Fields.FirstOrDefault(f => f.Tag == tag);

    // ------------------------------------------------------------------------------------
    // TIFF parsing
    // ------------------------------------------------------------------------------------

    ushort U16(int off) => LittleEndian ? BinaryPrimitives.ReadUInt16LittleEndian(Buf.AsSpan(off)) : BinaryPrimitives.ReadUInt16BigEndian(Buf.AsSpan(off));
    uint U32(int off) => LittleEndian ? BinaryPrimitives.ReadUInt32LittleEndian(Buf.AsSpan(off)) : BinaryPrimitives.ReadUInt32BigEndian(Buf.AsSpan(off));
    ulong U64(int off) => LittleEndian ? BinaryPrimitives.ReadUInt64LittleEndian(Buf.AsSpan(off)) : BinaryPrimitives.ReadUInt64BigEndian(Buf.AsSpan(off));

    /// <summary>Parse raw TIFF-structured EXIF data. Returns null when the header is invalid.</summary>
    public static ExifData? ReadRaw(byte[] data)
    {
        if (data.Length < 8) return null;
        var exif = new ExifData(data);
        if (data[0] == 'I' && data[1] == 'I') exif.LittleEndian = true;
        else if (data[0] == 'M' && data[1] == 'M') exif.LittleEndian = false;
        else return null;
        if (exif.U16(2) != 42) return null;
        uint ifdOffset = exif.U32(4);
        int ifdNum = 0;
        while (ifdOffset != 0)
        {
            if (ifdNum >= 8) break; // Limit the IFD count to 8.
            var next = exif.ParseIfd((int)Math.Min(ifdOffset, int.MaxValue), ExifContext.Tiff, ifdNum);
            if (next is null) break;
            ifdOffset = next.Value;
            ifdNum++;
        }
        return exif;
    }

    static int UnitLength(ushort type) => type switch
    {
        1 or 2 or 6 or 7 => 1,
        3 or 8 => 2,
        4 or 9 or 11 => 4,
        5 or 10 or 12 => 8,
        _ => 0,
    };

    /// <summary>Returns the next IFD offset, or null on a fatal (truncated) error.</summary>
    uint? ParseIfd(int offset, ExifContext ctx, int ifdNum)
    {
        if (offset < 0 || Buf.Length < offset || Buf.Length - offset < 2) return null;
        int count = U16(offset);
        offset += 2;
        for (int i = 0; i < count; i++)
        {
            if (Buf.Length - offset < 12) return null;
            var entry = ParseEntry(offset);
            offset += 12;
            if (entry is not var (tagNum, value)) continue;
            var tag = new ExifTag(ctx, tagNum);
            ExifContext? child = null;
            if (tag == ExifTag.ExifIfdPointer) child = ExifContext.Exif;
            else if (tag == ExifTag.GpsInfoIfdPointer) child = ExifContext.Gps;
            else if (tag == ExifTag.InteropIfdPointer) child = ExifContext.Interop;
            if (child is { } childCtx)
            {
                if (value.GetUInt(0) is { } ptr) ParseIfd((int)Math.Min(ptr, int.MaxValue), childCtx, ifdNum);
                continue;
            }
            var field = new ExifField(tag, ifdNum, value);
            Fields.Add(field);
            _map[(ifdNum, tag)] = field; // later entries win, like a HashMap collect
        }
        if (Buf.Length - offset < 4) return null;
        return U32(offset);
    }

    (ushort, ExifValue)? ParseEntry(int offset)
    {
        ushort tag = U16(offset);
        ushort type = U16(offset + 2);
        uint cnt = U32(offset + 4);
        int unit = UnitLength(type);
        long valLen = (long)unit * cnt;
        int valOfs;
        if (valLen <= 4) valOfs = offset + 8;
        else
        {
            uint ofs = U32(offset + 8);
            if (Buf.Length < ofs || Buf.Length - ofs < valLen) return null; // truncated field value
            valOfs = (int)ofs;
        }
        return (tag, DecodeValue(type, cnt, valOfs));
    }

    ExifValue DecodeValue(ushort type, uint count, int ofs)
    {
        var v = new ExifValue { Type = type, Count = count };
        int n = (int)count;
        switch (type)
        {
            case 1 or 6 or 7:
                v.Bytes = Buf.AsSpan(ofs, n).ToArray();
                break;
            case 2:
            {
                var parts = new List<byte[]>();
                int start = ofs, end = ofs + n;
                for (int i = ofs; i <= end; i++)
                {
                    if (i == end || Buf[i] == 0)
                    {
                        parts.Add(Buf.AsSpan(start, i - start).ToArray());
                        start = i + 1;
                    }
                }
                if (parts.Count > 0 && parts[^1].Length == 0) parts.RemoveAt(parts.Count - 1);
                v.Ascii = parts;
                break;
            }
            case 3:
                v.Shorts = new ushort[n];
                for (int i = 0; i < n; i++) v.Shorts[i] = U16(ofs + i * 2);
                break;
            case 4:
                v.Longs = new uint[n];
                for (int i = 0; i < n; i++) v.Longs[i] = U32(ofs + i * 4);
                break;
            case 5:
                v.Rationals = new Rational[n];
                for (int i = 0; i < n; i++) v.Rationals[i] = new Rational(U32(ofs + i * 8), U32(ofs + i * 8 + 4));
                break;
            case 8:
                v.SShorts = new short[n];
                for (int i = 0; i < n; i++) v.SShorts[i] = (short)U16(ofs + i * 2);
                break;
            case 9:
                v.SLongs = new int[n];
                for (int i = 0; i < n; i++) v.SLongs[i] = (int)U32(ofs + i * 4);
                break;
            case 10:
                v.SRationals = new SRational[n];
                for (int i = 0; i < n; i++) v.SRationals[i] = new SRational((int)U32(ofs + i * 8), (int)U32(ofs + i * 8 + 4));
                break;
            case 11:
                v.Floats = new float[n];
                for (int i = 0; i < n; i++) v.Floats[i] = BitConverter.Int32BitsToSingle((int)U32(ofs + i * 4));
                break;
            case 12:
                v.Doubles = new double[n];
                for (int i = 0; i < n; i++) v.Doubles[i] = BitConverter.Int64BitsToDouble((long)U64(ofs + i * 8));
                break;
            default:
                v.UnknownOffset = (uint)ofs;
                break;
        }
        return v;
    }

    // ------------------------------------------------------------------------------------
    // Container parsing (JPEG, TIFF, PNG, WebP, HEIF)
    // ------------------------------------------------------------------------------------

    /// <summary>read_from_container over an in-memory buffer (possibly a truncated file prefix).</summary>
    public static ExifData? ReadFromContainer(byte[] data)
    {
        try
        {
            if (data.Length >= 4 && ((data[0] == 'I' && data[1] == 'I' && data[2] == 42 && data[3] == 0)
                                     || (data[0] == 'M' && data[1] == 'M' && data[2] == 0 && data[3] == 42)))
                return ReadRaw(data);
            if (data.Length >= 3 && data[0] == 0xFF && data[1] == 0xD8 && data[2] == 0xFF)
                return JpegExif(data) is { } j ? ReadRaw(j) : null;
            if (data.Length >= 8 && data.AsSpan(0, 8).SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
                return PngExif(data) is { } p ? ReadRaw(p) : null;
            if (data.Length >= 12 && data.AsSpan(4, 4).SequenceEqual("ftyp"u8))
                return HeifExif(data) is { } h ? ReadRaw(h) : null;
            if (data.Length >= 12 && data.AsSpan(0, 4).SequenceEqual("RIFF"u8) && data.AsSpan(8, 4).SequenceEqual("WEBP"u8))
                return WebpExif(data) is { } w ? ReadRaw(w) : null;
        }
        catch { }
        return null;
    }

    static byte[]? JpegExif(byte[] d)
    {
        int pos = 2;
        while (pos + 4 <= d.Length)
        {
            if (d[pos] != 0xFF) return null;
            byte marker = d[pos + 1];
            if (marker == 0xFF) { pos++; continue; }
            if (marker is 0xD9 or 0xDA) return null;
            if (marker is >= 0xD0 and <= 0xD7 or 0x01) { pos += 2; continue; }
            int len = d[pos + 2] << 8 | d[pos + 3];
            if (len < 2) return null;
            int segStart = pos + 4, segLen = len - 2;
            if (marker == 0xE1 && segStart + 6 <= d.Length && d.AsSpan(segStart, 6).SequenceEqual("Exif\0\0"u8))
            {
                int avail = Math.Min(segLen - 6, d.Length - segStart - 6);
                return avail > 0 ? d.AsSpan(segStart + 6, avail).ToArray() : null;
            }
            pos = segStart + segLen;
        }
        return null;
    }

    static byte[]? PngExif(byte[] d)
    {
        int pos = 8;
        while (pos + 8 <= d.Length)
        {
            int len = (int)BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos));
            var type = Encoding.ASCII.GetString(d, pos + 4, 4);
            if (len < 0 || pos + 8 + (long)len > d.Length) return null;
            if (type == "eXIf") return d.AsSpan(pos + 8, len).ToArray();
            if (type == "IEND") return null;
            pos += 12 + len;
        }
        return null;
    }

    static byte[]? WebpExif(byte[] d)
    {
        int pos = 12;
        while (pos + 8 <= d.Length)
        {
            var type = Encoding.ASCII.GetString(d, pos, 4);
            int len = (int)BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(pos + 4));
            if (len < 0 || pos + 8 + (long)len > d.Length) return null;
            if (type == "EXIF")
            {
                var payload = d.AsSpan(pos + 8, len);
                // Some writers prefix the TIFF data with "Exif\0\0".
                return payload.StartsWith("Exif\0\0"u8) ? payload[6..].ToArray() : payload.ToArray();
            }
            pos += 8 + len + (len & 1);
        }
        return null;
    }

    /// <summary>HEIF: find the 'Exif' item via iinf/iloc in the meta box.</summary>
    static byte[]? HeifExif(byte[] d)
    {
        int pos = 0;
        while (pos + 8 <= d.Length)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos));
            var type = Encoding.ASCII.GetString(d, pos + 4, 4);
            int header = 8;
            if (size == 1)
            {
                if (pos + 16 > d.Length) return null;
                size = (long)BinaryPrimitives.ReadUInt64BigEndian(d.AsSpan(pos + 8));
                header = 16;
            }
            else if (size == 0) size = d.Length - pos;
            if (size < header) return null;
            if (type == "meta")
            {
                int start = pos + header + 4; // full box
                int end = (int)Math.Min(pos + size, d.Length);
                return HeifMetaExif(d, start, end);
            }
            pos += (int)Math.Min(size, int.MaxValue);
        }
        return null;
    }

    static byte[]? HeifMetaExif(byte[] d, int start, int end)
    {
        uint? exifItem = null;
        var locations = new Dictionary<uint, List<(long Offset, long Length)>>();
        int pos = start;
        while (pos + 8 <= end)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos));
            var type = Encoding.ASCII.GetString(d, pos + 4, 4);
            if (size < 8 || pos + size > end) break;
            int body = pos + 8;
            int boxEnd = (int)(pos + size);
            if (type == "iinf") exifItem = ParseIinf(d, body, boxEnd);
            else if (type == "iloc") ParseIloc(d, body, boxEnd, locations);
            pos = boxEnd;
        }
        if (exifItem is not { } item || !locations.TryGetValue(item, out var extents)) return null;
        using var ms = new MemoryStream();
        foreach (var (offset, length) in extents)
        {
            if (offset < 0 || offset >= d.Length) return null;
            long len = length == 0 ? d.Length - offset : Math.Min(length, d.Length - offset);
            ms.Write(d, (int)offset, (int)len);
        }
        var data = ms.ToArray();
        if (data.Length < 4) return null;
        long tiffOffset = BinaryPrimitives.ReadUInt32BigEndian(data);
        long startAt = 4 + tiffOffset;
        return startAt < data.Length ? data.AsSpan((int)startAt).ToArray() : null;
    }

    static uint? ParseIinf(byte[] d, int pos, int end)
    {
        byte version = d[pos];
        pos += 4;
        uint count;
        if (version == 0) { count = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(pos)); pos += 2; }
        else { count = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos)); pos += 4; }
        for (uint i = 0; i < count && pos + 8 <= end; i++)
        {
            long size = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos));
            var type = Encoding.ASCII.GetString(d, pos + 4, 4);
            if (size < 8) return null;
            if (type == "infe")
            {
                int b = pos + 8;
                byte v = d[b];
                b += 4;
                if (v >= 2)
                {
                    uint id;
                    if (v == 2) { id = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(b)); b += 2; }
                    else { id = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(b)); b += 4; }
                    b += 2; // protection index
                    var itemType = Encoding.ASCII.GetString(d, b, 4);
                    if (itemType == "Exif") return id;
                }
            }
            pos += (int)size;
        }
        return null;
    }

    static void ParseIloc(byte[] d, int pos, int end, Dictionary<uint, List<(long, long)>> locations)
    {
        byte version = d[pos];
        pos += 4;
        int offsetSize = d[pos] >> 4, lengthSize = d[pos] & 0xF, baseOffsetSize = d[pos + 1] >> 4;
        int indexSize = version is 1 or 2 ? d[pos + 1] & 0xF : 0;
        pos += 2;
        uint itemCount;
        if (version < 2) { itemCount = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(pos)); pos += 2; }
        else { itemCount = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos)); pos += 4; }

        long ReadN(int n)
        {
            long value = 0;
            for (int i = 0; i < n; i++) value = (value << 8) | d[pos + i];
            pos += n;
            return value;
        }

        for (uint i = 0; i < itemCount && pos < end; i++)
        {
            uint id = version < 2 ? (uint)ReadN(2) : (uint)ReadN(4);
            int constructionMethod = 0;
            if (version is 1 or 2) constructionMethod = (int)(ReadN(2) & 0xF);
            ReadN(2); // data reference index
            long baseOffset = ReadN(baseOffsetSize);
            int extentCount = (int)ReadN(2);
            var extents = new List<(long, long)>();
            for (int e = 0; e < extentCount; e++)
            {
                if (indexSize > 0) ReadN(indexSize);
                long offset = ReadN(offsetSize);
                long length = ReadN(lengthSize);
                extents.Add((baseOffset + offset, length));
            }
            if (constructionMethod == 0) locations[id] = extents;
        }
    }

    // ------------------------------------------------------------------------------------
    // Display formatting (kamadak-exif display_value().with_unit())
    // ------------------------------------------------------------------------------------

    /// <summary>Rust's f64 Display: shortest round-trip digits, never exponent notation.</summary>
    public static string RustFloat(double d)
    {
        if (double.IsNaN(d)) return "NaN";
        if (double.IsPositiveInfinity(d)) return "inf";
        if (double.IsNegativeInfinity(d)) return "-inf";
        var s = d.ToString("R", CultureInfo.InvariantCulture);
        int e = s.IndexOfAny(['E', 'e']);
        if (e < 0) return s;
        int exp = int.Parse(s[(e + 1)..], CultureInfo.InvariantCulture);
        var mantissa = s[..e];
        bool negative = mantissa.StartsWith('-');
        if (negative) mantissa = mantissa[1..];
        int dot = mantissa.IndexOf('.');
        var digits = dot < 0 ? mantissa : mantissa.Remove(dot, 1);
        int pointPos = (dot < 0 ? mantissa.Length : dot) + exp;
        string result;
        if (pointPos <= 0) result = "0." + new string('0', -pointPos) + digits;
        else if (pointPos >= digits.Length) result = digits + new string('0', pointPos - digits.Length);
        else result = digits[..pointPos] + "." + digits[pointPos..];
        return negative ? "-" + result : result;
    }

    public static string RustFloat(float f) =>
        float.IsNaN(f) ? "NaN" : float.IsPositiveInfinity(f) ? "inf" : float.IsNegativeInfinity(f) ? "-inf"
        : RustFloat(double.Parse(f.ToString("R", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture));

    static string SubAscii(byte[] bytes)
    {
        var sb = new StringBuilder("\"");
        foreach (var c in bytes)
        {
            if (c is (byte)'\\' or (byte)'"') sb.Append('\\').Append((char)c);
            else if (c is >= 0x20 and <= 0x7e) sb.Append((char)c);
            else sb.Append("\\x").Append(c.ToString("x2"));
        }
        return sb.Append('"').ToString();
    }

    static string DDefault(ExifValue v) => v.Type switch
    {
        1 => string.Join(", ", v.Bytes!),
        2 => string.Join(", ", v.Ascii!.Select(SubAscii)),
        3 => string.Join(", ", v.Shorts!),
        4 => string.Join(", ", v.Longs!),
        5 => string.Join(", ", v.Rationals!.Select(r => $"{r.Num}/{r.Denom}")),
        6 => string.Join(", ", v.Bytes!.Select(b => (sbyte)b)),
        7 => "0x" + Convert.ToHexStringLower(v.Bytes!),
        8 => string.Join(", ", v.SShorts!),
        9 => string.Join(", ", v.SLongs!),
        10 => string.Join(", ", v.SRationals!.Select(r => (r.Num < 0 ? "-" : "") + $"{(uint)Math.Abs((long)r.Num)}/{r.Denom}")),
        11 => string.Join(", ", v.Floats!.Select(RustFloat)),
        12 => string.Join(", ", v.Doubles!.Select(RustFloat)),
        _ => $"unknown value (type={v.Type}, count={v.Count}, offset=0x{v.UnknownOffset:x})",
    };

    static string DDecimal(ExifValue v) => v.Type switch
    {
        5 => string.Join(", ", v.Rationals!.Select(r => RustFloat(r.ToF64()))),
        10 => string.Join(", ", v.SRationals!.Select(r => RustFloat(r.ToF64()))),
        _ => DDefault(v),
    };

    static string DExpTime(ExifValue v)
    {
        if (v.Type == 5 && v.Rationals!.Length > 0)
        {
            var et = v.Rationals[0];
            if (et.Num >= et.Denom) return RustFloat(et.ToF64());
            if (et.Num != 0) return "1/" + RustFloat((double)et.Denom / et.Num);
        }
        return DDefault(v);
    }

    static string DGpsLatLongRef(ExifValue v)
    {
        if (v.Type == 2 && v.Ascii!.Count > 0 && v.Ascii[0] is [var c] && c is >= (byte)'A' and <= (byte)'Z')
            return ((char)c).ToString();
        return DDefault(v);
    }

    /// <summary>display_value().with_unit() for the tags Lap reads as strings.</summary>
    public string DisplayWithUnit(ExifField field)
    {
        var tag = field.Tag;
        var v = field.Value;
        if (tag == ExifTag.ExposureTime) return DExpTime(v) + " s";
        if (tag == ExifTag.FNumber) return "f/" + DDecimal(v);
        if (tag == ExifTag.FocalLength) return DDecimal(v) + " mm";
        if (tag == ExifTag.ExposureBiasValue) return DDecimal(v) + " EV";
        if (tag == ExifTag.GpsLatitudeRef || tag == ExifTag.GpsLongitudeRef) return DGpsLatLongRef(v);
        return DDefault(v);
    }

    /// <summary>display_value() without unit (used for GPS refs).</summary>
    public static string DisplayValue(ExifField field) =>
        field.Tag == ExifTag.GpsLatitudeRef || field.Tag == ExifTag.GpsLongitudeRef ? DGpsLatLongRef(field.Value) : DDefault(field.Value);
}

/// <summary>Permissive EXIF readers used by indexing (t_image::read_exif_*).</summary>
public static class ExifReader
{
    /// <summary>Container read, then "Exif\0\0" and TIFF signature scans over a byte buffer.</summary>
    public static ExifData? ReadFromBytesPermissive(byte[] data)
    {
        try
        {
            if (ExifData.ReadFromContainer(data) is { } exif) return exif;
            int pos = data.AsSpan().IndexOf("Exif\0\0"u8);
            if (pos >= 0 && pos + 6 < data.Length && ExifData.ReadRaw(data.AsSpan(pos + 6).ToArray()) is { } e2) return e2;
            foreach (var sig in new[] { "II\x2a\0"u8.ToArray(), "MM\0\x2a"u8.ToArray() })
            {
                int p = data.AsSpan().IndexOf(sig);
                if (p >= 0 && ExifData.ReadRaw(data.AsSpan(p).ToArray()) is { } e3) return e3;
            }
        }
        catch { }
        return null;
    }

    /// <summary>Walk JPEG segments for APP1/Exif, then fall back to scanning the first 128 KiB.</summary>
    public static ExifData? ReadPermissive(string filePath)
    {
        try
        {
            using var f = File.OpenRead(filePath);
            var header = new byte[2];
            if (f.ReadAtLeast(header, 2, false) == 2 && header[0] == 0xFF && header[1] == 0xD8)
            {
                var marker = new byte[2];
                var lenBytes = new byte[2];
                while (f.ReadAtLeast(marker, 2, false) == 2)
                {
                    if (marker[0] != 0xFF || marker[1] is 0xD9 or 0xDA) break;
                    if (f.ReadAtLeast(lenBytes, 2, false) < 2) break;
                    int len = lenBytes[0] << 8 | lenBytes[1];
                    if (len < 2) break;
                    int segLen = len - 2;
                    if (marker[1] == 0xE1)
                    {
                        var seg = new byte[segLen];
                        if (f.ReadAtLeast(seg, segLen, false) < segLen) break;
                        if (seg.AsSpan().StartsWith("Exif\0\0"u8) && ExifData.ReadRaw(seg.AsSpan(6).ToArray()) is { } exif)
                            return exif;
                    }
                    else f.Seek(segLen, SeekOrigin.Current);
                }
            }
        }
        catch { }
        return ReadFromBytesPermissive(ReadPrefix(filePath, 128 * 1024) ?? []);
    }

    public static byte[]? ReadPrefix(string path, int max)
    {
        try
        {
            using var f = File.OpenRead(path);
            var buf = new byte[max];
            int n = f.ReadAtLeast(buf, max, throwOnEndOfStream: false);
            Array.Resize(ref buf, n);
            return buf;
        }
        catch { return null; }
    }

    /// <summary>
    /// A field as text. ASCII values keep their text as written (only whitespace is trimmed and
    /// lines joined); other values use the display-with-unit text with its quoting removed.
    /// </summary>
    public static string? GetField(ExifData? exif, ExifTag tag)
    {
        if (exif?.GetFieldAny(tag) is not { } field) return null;
        if (field.Value.Type == 2)
        {
            var text = AsciiText(field.Value);
            if (text is null) return null;
            text = string.Join(" ", text.Split('\n').Select(l => l.TrimEnd('\r').Trim()).Where(l => l.Length > 0)).Trim();
            return text.Length == 0 ? null : text;
        }
        var raw = exif.DisplayWithUnit(field);

        var cleaned = string.Join(" ", raw.Replace("\"", "").Replace("'", "")
            .Split('\n')
            .Select(line =>
            {
                var s = line.TrimEnd('\r').Trim();
                while (s.Length > 0 && IsAsciiPunctuation(s[^1]) && s[^1] is not ('(' or ')')) s = s[..^1];
                return s;
            })
            .Where(s => s.Length > 0));
        cleaned = cleaned.Trim();
        return cleaned.Length == 0 ? null : cleaned;
    }

    /// <summary>
    /// An ASCII value's text: it ends at the first NUL (bytes after it are padding or junk, e.g.
    /// "ION230\0F"). Many writers put UTF-8 or Latin-1 in ASCII fields, so decode leniently.
    /// </summary>
    public static string? AsciiText(ExifValue value)
    {
        var first = value.Ascii?.FirstOrDefault(s => s.Length > 0 && s[0] != 0);
        if (first is null) return null;
        int end = Array.IndexOf(first, (byte)0);
        var bytes = end < 0 ? first : first[..end];
        return DecodeText(bytes);
    }

    static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <summary>UTF-8 when the bytes are valid UTF-8, otherwise Latin-1.</summary>
    public static string DecodeText(ReadOnlySpan<byte> bytes)
    {
        try { return StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { return Encoding.Latin1.GetString(bytes); }
    }

    static bool IsAsciiPunctuation(char c) =>
        c is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';

    /// <summary>A very aggressive binary scan for the Orientation tag (0x0112, SHORT, count 1).</summary>
    public static int? ScanOrientationBinary(ReadOnlySpan<byte> data)
    {
        ReadOnlySpan<byte> le = [0x12, 0x01, 0x03, 0x00, 0x01, 0x00, 0x00, 0x00];
        ReadOnlySpan<byte> be = [0x01, 0x12, 0x00, 0x03, 0x00, 0x00, 0x00, 0x01];
        int pos = IndexOfWindow(data, le, 12);
        if (pos >= 0 && data[pos + 8] is >= 1 and <= 8) return data[pos + 8];
        pos = IndexOfWindow(data, be, 12);
        if (pos >= 0 && data[pos + 9] is >= 1 and <= 8) return data[pos + 9];
        return null;
    }

    /// <summary>First position where a window of <paramref name="window"/> bytes starts with the pattern.</summary>
    static int IndexOfWindow(ReadOnlySpan<byte> data, ReadOnlySpan<byte> pattern, int window)
    {
        int limit = data.Length - window;
        int from = 0;
        while (from <= limit)
        {
            int rel = data[from..].IndexOf(pattern);
            if (rel < 0) return -1;
            int pos = from + rel;
            return pos <= limit ? pos : -1;
        }
        return -1;
    }

    public static int GetImageOrientation(string filePath)
    {
        var data = ReadPrefix(filePath, 128 * 1024);
        if (data is null) return 1;
        if (ReadFromBytesPermissive(data) is { } exif
            && exif.GetFieldAny(ExifTag.Orientation)?.Value.GetUInt(0) is { } o)
            return (int)o;
        return ScanOrientationBinary(data) ?? 1;
    }

    public static int GetOrientationFromBytes(byte[] data)
    {
        if (ReadFromBytesPermissive(data) is not { } exif) return 1;
        return exif.GetField(ExifTag.Orientation)?.Value.GetUInt(0) is { } o ? (int)o : 1;
    }
}
