using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using ImageMagick;

namespace Photo.Library.Media;

/// <summary>
/// Extracts human-readable generation metadata from AI-created PNG files by walking PNG
/// chunks without decoding pixels (NovelAI's alpha-channel fallback is the exception).
/// </summary>
public static class AiPng
{
    static readonly byte[] PngSignature = [137, 80, 78, 71, 13, 10, 26, 10];
    const int MaxTextChunkBytes = 512 * 1024;
    const int MaxCommentBytes = 64 * 1024;
    const int MaxChunks = 4096;
    const int MaxStealthBits = 15 * 8 + 32 + MaxTextChunkBytes * 8;

    /// <summary>AI generation metadata suitable for the file comment, or null.</summary>
    public static string? ExtractComment(string filePath)
    {
        if (!string.Equals(Path.GetExtension(filePath), ".png", StringComparison.OrdinalIgnoreCase)) return null;
        try
        {
            using var reader = new BinaryReader(new BufferedStream(File.OpenRead(filePath)));
            var signature = reader.ReadBytes(8);
            if (!signature.AsSpan().SequenceEqual(PngSignature)) return null;

            var candidates = new List<(int Priority, string Comment)>();
            for (int i = 0; i < MaxChunks; i++)
            {
                var header = reader.ReadBytes(8);
                if (header.Length < 8) break;
                int length = (int)(uint)(header[0] << 24 | header[1] << 16 | header[2] << 8 | header[3]);
                var type = Encoding.ASCII.GetString(header, 4, 4);
                if (type == "IEND") break;
                bool isText = type is "tEXt" or "zTXt" or "iTXt";
                if (!isText || length > MaxTextChunkBytes || length < 0)
                {
                    reader.BaseStream.Seek((long)(uint)length + 4, SeekOrigin.Current);
                    continue;
                }
                var data = reader.ReadBytes(length);
                if (data.Length < length) return null;
                if (reader.ReadBytes(4).Length < 4) return null;

                (string Keyword, string Value)? text = type switch
                {
                    "tEXt" => ParseTextChunk(data),
                    "zTXt" => ParseCompressedTextChunk(data),
                    "iTXt" => ParseInternationalTextChunk(data),
                    _ => null,
                };
                if (text is { } t && FormatAiMetadata(t.Keyword, t.Value) is { } c) candidates.Add(c);
            }

            // Stable sort by priority, descending (first candidate wins on ties).
            var best = candidates.Select((c, idx) => (c, idx)).OrderByDescending(x => x.c.Priority).ThenBy(x => x.idx)
                .Select(x => x.c.Comment).FirstOrDefault();
            return best ?? ExtractStealthComment(filePath);
        }
        catch { return null; }
    }

    /// <summary>NovelAI stores a gzip payload in the alpha channel's least significant bits.</summary>
    static string? ExtractStealthComment(string filePath)
    {
        // Check IHDR first: only 8-bit non-interlaced RGBA can carry the payload.
        using (var f = File.OpenRead(filePath))
        {
            var head = new byte[33];
            if (f.ReadAtLeast(head, 33, throwOnEndOfStream: false) < 33) return null;
            if (!head.AsSpan(12, 4).SequenceEqual("IHDR"u8)) return null;
            if (head[24] != 8 || head[25] != 6 || head[28] != 0) return null;
        }

        using var image = new MagickImage(filePath);
        int width = (int)image.Width, height = (int)image.Height;
        long pixelCount = (long)width * height;
        int bitLimit = (int)Math.Min(pixelCount, MaxStealthBits);
        var alphaBits = new byte[(bitLimit + 7) / 8];
        using (var pixels = image.GetPixels())
        {
            var alpha = pixels.ToByteArray(0, 0, (uint)width, (uint)height, "A")!;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    int bitIndex = x * height + y;
                    if (bitIndex >= bitLimit) continue;
                    int a = alpha[y * width + x] & 1;
                    alphaBits[bitIndex / 8] |= (byte)(a << (7 - bitIndex % 8));
                }
            }
        }

        var bitReader = new StealthBitReader(alphaBits, width, height);
        var magic = bitReader.ReadBytes("stealth_pngcomp".Length);
        if (magic is null || !magic.AsSpan().SequenceEqual("stealth_pngcomp"u8)) return null;
        if (bitReader.ReadU32() is not { } lenBits || lenBits % 8 != 0) return null;
        int compressedLen = (int)(lenBits / 8);
        if (compressedLen == 0 || compressedLen > MaxTextChunkBytes) return null;
        var compressed = bitReader.ReadBytes(compressedLen);
        if (compressed is null) return null;

        byte[] decoded;
        using (var gz = new GZipStream(new MemoryStream(compressed), CompressionMode.Decompress))
            decoded = ReadBounded(gz, MaxCommentBytes + 1);
        if (decoded.Length > MaxCommentBytes) return null;

        var metadata = JsonNode.Parse(decoded);
        var comment = metadata?["Comment"];
        if (comment is null) return null;
        if (comment is JsonValue v && v.TryGetValue<string>(out var commentJson))
        {
            try
            {
                if (JsonNode.Parse(commentJson) is { } nested) return FormatJsonValue(nested);
            }
            catch { }
            return Normalize(commentJson);
        }
        return FormatJsonValue(comment);
    }

    sealed class StealthBitReader(byte[] alphaBits, int width, int height)
    {
        int _x, _y;

        int? ReadBit()
        {
            if (_x >= width || _y >= height) return null;
            // NovelAI flattens alpha.T, so pixels are traversed column-major.
            long bitIndex = (long)_x * height + _y;
            if (bitIndex / 8 >= alphaBits.Length) return null;
            int bit = (alphaBits[bitIndex / 8] >> (int)(7 - bitIndex % 8)) & 1;
            _y++;
            if (_y >= height) { _y = 0; _x++; }
            return bit;
        }

        public byte[]? ReadBytes(int length)
        {
            var result = new byte[length];
            for (int i = 0; i < length; i++)
            {
                int value = 0;
                for (int b = 0; b < 8; b++)
                {
                    if (ReadBit() is not { } bit) return null;
                    value = (value << 1) | bit;
                }
                result[i] = (byte)value;
            }
            return result;
        }

        public uint? ReadU32() =>
            ReadBytes(4) is { } b ? (uint)(b[0] << 24 | b[1] << 16 | b[2] << 8 | b[3]) : null;
    }

    static byte[] ReadBounded(Stream s, int max)
    {
        using var ms = new MemoryStream();
        var buf = new byte[8192];
        int n;
        while (ms.Length < max && (n = s.Read(buf, 0, (int)Math.Min(buf.Length, max - ms.Length))) > 0) ms.Write(buf, 0, n);
        return ms.ToArray();
    }

    static (string, string)? ParseTextChunk(byte[] data)
    {
        int sep = Array.IndexOf(data, (byte)0);
        if (sep < 0) return null;
        return (DecodeLatin1(data.AsSpan(0, sep)), DecodeLatin1(data.AsSpan(sep + 1)));
    }

    static (string, string)? ParseCompressedTextChunk(byte[] data)
    {
        int sep = Array.IndexOf(data, (byte)0);
        if (sep < 0 || sep + 1 >= data.Length || data[sep + 1] != 0) return null;
        var value = DecompressText(data.AsSpan(sep + 2).ToArray(), latin1: true);
        return value is null ? null : (DecodeLatin1(data.AsSpan(0, sep)), value);
    }

    static (string, string)? ParseInternationalTextChunk(byte[] data)
    {
        int keywordEnd = Array.IndexOf(data, (byte)0);
        if (keywordEnd < 0 || keywordEnd + 2 >= data.Length) return null;
        byte flag = data[keywordEnd + 1], method = data[keywordEnd + 2];
        if (flag > 1 || (flag == 1 && method != 0)) return null;
        int languageStart = keywordEnd + 3;
        int languageEnd = Array.IndexOf(data, (byte)0, languageStart);
        if (languageEnd < 0) return null;
        int translatedStart = languageEnd + 1;
        int translatedEnd = Array.IndexOf(data, (byte)0, translatedStart);
        if (translatedEnd < 0) return null;
        var text = data.AsSpan(translatedEnd + 1).ToArray();
        string? value;
        if (flag == 1) value = DecompressText(text, latin1: false);
        else
        {
            try { value = new UTF8Encoding(false, true).GetString(text); }
            catch { return null; }
        }
        return value is null ? null : (DecodeLatin1(data.AsSpan(0, keywordEnd)), value);
    }

    static string? DecompressText(byte[] data, bool latin1)
    {
        try
        {
            using var z = new ZLibStream(new MemoryStream(data), CompressionMode.Decompress);
            var output = ReadBounded(z, MaxCommentBytes + 1);
            if (output.Length > MaxCommentBytes) return null;
            if (latin1) return DecodeLatin1(output);
            return new UTF8Encoding(false, true).GetString(output);
        }
        catch { return null; }
    }

    static string DecodeLatin1(ReadOnlySpan<byte> bytes)
    {
        try { return new UTF8Encoding(false, true).GetString(bytes); }
        catch { return Encoding.Latin1.GetString(bytes); }
    }

    static (int, string)? FormatAiMetadata(string keyword, string value)
    {
        switch (keyword.Trim().ToLowerInvariant())
        {
            // Automatic1111, Forge, and Fooocus use this plain-text representation.
            case "parameters":
                return Normalize(value) is { } p ? (100, p) : null;
            // InvokeAI and others use JSON under one of these keys.
            case "sd-metadata" or "invokeai_metadata" or "metadata" or "comment":
                return FormatJsonMetadata(value) is { } j ? (90, j) : null;
            // ComfyUI stores a JSON prompt graph under "prompt".
            case "prompt":
                return FormatPromptMetadata(value) is { } pr ? (80, pr) : null;
            default:
                return null;
        }
    }

    static string? FormatPromptMetadata(string value)
    {
        JsonNode? parsed = null;
        try { parsed = JsonNode.Parse(value); } catch { }
        if (parsed is not null)
        {
            var (positive, negative) = ComfyPromptSections(parsed);
            if (positive.Count > 0 || negative.Count > 0)
            {
                var sections = new List<string>();
                if (positive.Count > 0) sections.Add($"Prompt:\n{string.Join("\n\n", positive)}");
                if (negative.Count > 0) sections.Add($"Negative prompt:\n{string.Join("\n\n", negative)}");
                return Normalize(string.Join("\n", sections));
            }
            return FormatJsonValue(parsed);
        }
        return Normalize(value) is { } prompt ? $"Prompt:\n{prompt}" : null;
    }

    static string? FormatJsonMetadata(string value)
    {
        try { return JsonNode.Parse(value) is { } parsed ? FormatJsonValue(parsed) : null; }
        catch { return null; }
    }

    static string? FormatJsonValue(JsonNode value)
    {
        if (value is not JsonObject obj) return null;
        var lines = new List<string>();
        AppendString(obj, "prompt", "Prompt", lines);
        AppendString(obj, "positive_prompt", "Prompt", lines);
        AppendString(obj, "negative_prompt", "Negative prompt", lines);
        AppendString(obj, "uc", "Negative prompt", lines);
        AppendValue(obj, "model", "Model", lines);
        AppendValue(obj, "seed", "Seed", lines);
        AppendValue(obj, "steps", "Steps", lines);
        AppendValue(obj, "sampler", "Sampler", lines);
        AppendValue(obj, "sampler_name", "Sampler", lines);
        AppendValue(obj, "cfg_scale", "CFG scale", lines);
        AppendValue(obj, "cfg", "CFG scale", lines);
        AppendValue(obj, "scale", "CFG scale", lines);
        return Normalize(string.Join("\n", lines));
    }

    static void AppendString(JsonObject obj, string key, string label, List<string> lines)
    {
        if (obj[key] is JsonValue v && v.TryGetValue<string>(out var s) && s.Trim().Length > 0)
            lines.Add($"{label}:\n{s.Trim()}");
    }

    static void AppendValue(JsonObject obj, string key, string label, List<string> lines)
    {
        if (obj[key] is not JsonValue v) return;
        string text;
        switch (v.GetValueKind())
        {
            case System.Text.Json.JsonValueKind.String:
                var s = v.GetValue<string>();
                if (s.Trim().Length == 0) return;
                text = s.Trim();
                break;
            case System.Text.Json.JsonValueKind.Number:
                text = v.ToJsonString();
                break;
            case System.Text.Json.JsonValueKind.True: text = "true"; break;
            case System.Text.Json.JsonValueKind.False: text = "false"; break;
            default: return;
        }
        if (!lines.Any(l => l.StartsWith($"{label}:", StringComparison.Ordinal))) lines.Add($"{label}: {text}");
    }

    static (List<string> Positive, List<string> Negative) ComfyPromptSections(JsonNode value)
    {
        if (value is not JsonObject nodes) return ([], []);
        var textNodes = new Dictionary<string, string>();
        foreach (var (id, node) in nodes)
        {
            if (node is not JsonObject n) continue;
            var classType = n["class_type"] is JsonValue ct && ct.TryGetValue<string>(out var c) ? c : "";
            if (!classType.Contains("CLIPTextEncode")) continue;
            if (n["inputs"] is JsonObject inputs && inputs["text"] is JsonValue tv && tv.TryGetValue<string>(out var text)
                && text.Trim().Length > 0)
                textNodes[id] = text.Trim();
        }

        var positive = new List<string>();
        var negative = new List<string>();
        bool classified = false;
        foreach (var (_, node) in nodes)
        {
            if (node is not JsonObject n || n["inputs"] is not JsonObject inputs) continue;
            foreach (var (field, target) in new[] { ("positive", positive), ("negative", negative) })
            {
                if (inputs[field] is JsonArray link && link.Count > 0 && link[0] is JsonValue lv
                    && lv.TryGetValue<string>(out var linkId) && textNodes.TryGetValue(linkId, out var text))
                {
                    target.Add(text);
                    classified = true;
                }
            }
        }
        if (!classified) positive.AddRange(textNodes.Values);
        positive = positive.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        negative = negative.Distinct().OrderBy(s => s, StringComparer.Ordinal).ToList();
        return (positive, negative);
    }

    static string? Normalize(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.Length == 0) return null;
        var bytes = Encoding.UTF8.GetBytes(trimmed);
        if (bytes.Length <= MaxCommentBytes) return trimmed;
        int end = MaxCommentBytes;
        while (end > 0 && (bytes[end] & 0xC0) == 0x80) end--;
        return Encoding.UTF8.GetString(bytes, 0, end);
    }
}
