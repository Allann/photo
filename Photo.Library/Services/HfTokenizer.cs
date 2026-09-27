using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Photo.Library.Services;

/// <summary>
/// A minimal Hugging Face tokenizer.json reader covering the two tokenizers Lap uses:
/// CLIP's byte-level BPE (with an end-of-word suffix) and BERT-style WordPiece (used by the
/// multilingual sentence-transformers text model).
/// </summary>
public sealed class HfTokenizer
{
    public sealed record Encoding(long[] Ids, long[] AttentionMask);

    readonly Dictionary<string, int> _vocab;
    readonly Dictionary<(string, string), int> _merges = [];
    readonly string _modelType;
    readonly string _endOfWordSuffix = "";
    readonly string _continuingSubwordPrefix = "##";
    readonly int _maxInputCharsPerWord = 100;
    readonly int? _unkId;
    readonly Regex? _splitRegex;
    readonly bool _lowercase, _nfc, _collapseWhitespace, _bertNormalizer, _bertStripAccents, _handleChineseChars = true;
    readonly int[] _prefixIds = [];
    readonly int[] _suffixIds = [];
    readonly int? _maxLength;
    readonly Dictionary<string, List<string>> _bpeCache = [];
    /// <summary>Added (special) tokens matched literally in the input before normalization, longest first.</summary>
    readonly List<(string Content, int Id)> _addedTokens = [];

    static readonly char[] ByteToUnicode = BuildByteToUnicode();

    static char[] BuildByteToUnicode()
    {
        var map = new char[256];
        var bs = new List<int>();
        for (int b = '!'; b <= '~'; b++) bs.Add(b);
        for (int b = 0xA1; b <= 0xAC; b++) bs.Add(b);
        for (int b = 0xAE; b <= 0xFF; b++) bs.Add(b);
        int n = 0;
        for (int b = 0; b < 256; b++)
        {
            if (bs.Contains(b)) map[b] = (char)b;
            else map[b] = (char)(256 + n++);
        }
        return map;
    }

    HfTokenizer(JsonObject root)
    {
        var model = root["model"] as JsonObject ?? throw new PhotoLibraryException("tokenizer.json has no model");
        _modelType = (string?)model["type"] ?? "BPE";
        _vocab = [];
        if (model["vocab"] is JsonObject vocab)
            foreach (var (token, id) in vocab) _vocab[token] = (int)id!;

        if (_modelType == "BPE")
        {
            _endOfWordSuffix = (string?)model["end_of_word_suffix"] ?? "";
            _continuingSubwordPrefix = (string?)model["continuing_subword_prefix"] ?? "";
            if (model["merges"] is JsonArray merges)
            {
                int rank = 0;
                foreach (var m in merges)
                {
                    string a, b;
                    if (m is JsonArray pair) { a = (string)pair[0]!; b = (string)pair[1]!; }
                    else
                    {
                        var s = (string)m!;
                        int sp = s.IndexOf(' ');
                        a = s[..sp];
                        b = s[(sp + 1)..];
                    }
                    _merges.TryAdd((a, b), rank++);
                }
            }
        }
        else if (_modelType == "WordPiece")
        {
            _continuingSubwordPrefix = (string?)model["continuing_subword_prefix"] ?? "##";
            _maxInputCharsPerWord = (int?)model["max_input_chars_per_word"] ?? 100;
        }
        else throw new PhotoLibraryException($"Unsupported tokenizer model: {_modelType}");

        if ((string?)model["unk_token"] is { } unk && _vocab.TryGetValue(unk, out var unkId)) _unkId = unkId;

        foreach (var n in Flatten(root["normalizer"], "normalizers"))
        {
            switch ((string?)n["type"])
            {
                case "NFC": _nfc = true; break;
                case "Lowercase": _lowercase = true; break;
                case "Replace" when n["pattern"] is JsonObject pattern && pattern["Regex"] is not null: _collapseWhitespace = true; break;
                case "BertNormalizer":
                    _bertNormalizer = true;
                    _lowercase = (bool?)n["lowercase"] ?? true;
                    _handleChineseChars = (bool?)n["handle_chinese_chars"] ?? true;
                    _bertStripAccents = (bool?)n["strip_accents"] ?? _lowercase;
                    break;
            }
        }

        foreach (var p in Flatten(root["pre_tokenizer"], "pretokenizers"))
        {
            if ((string?)p["type"] == "Split" && (string?)p["pattern"]?["Regex"] is { } pattern)
                _splitRegex = new Regex(pattern, RegexOptions.Compiled);
        }

        if (root["post_processor"] is JsonObject post)
        {
            switch ((string?)post["type"])
            {
                case "RobertaProcessing" or "BertProcessing":
                    _prefixIds = [(int)post["cls"]![1]!];
                    _suffixIds = [(int)post["sep"]![1]!];
                    break;
                case "TemplateProcessing":
                    var special = post["special_tokens"] as JsonObject;
                    int[] Ids(string token) => special?[token]?["ids"] is JsonArray ids ? ids.Select(i => (int)i!).ToArray() : [];
                    var single = post["single"] as JsonArray ?? [];
                    var prefix = new List<int>();
                    var suffix = new List<int>();
                    bool seenSeq = false;
                    foreach (var piece in single)
                    {
                        if (piece?["Sequence"] is not null) { seenSeq = true; continue; }
                        if ((string?)piece?["SpecialToken"]?["id"] is { } tok) (seenSeq ? suffix : prefix).AddRange(Ids(tok));
                    }
                    _prefixIds = prefix.ToArray();
                    _suffixIds = suffix.ToArray();
                    break;
            }
        }
        if (root["truncation"] is JsonObject trunc) _maxLength = (int?)trunc["max_length"];
        if (root["added_tokens"] is JsonArray added)
        {
            foreach (var t in added.OfType<JsonObject>())
                if ((string?)t["content"] is { Length: > 0 } content && (int?)t["id"] is { } addedId) _addedTokens.Add((content, addedId));
            _addedTokens.Sort((a, b) => b.Content.Length.CompareTo(a.Content.Length));
        }
    }

    static IEnumerable<JsonObject> Flatten(JsonNode? node, string listKey)
    {
        if (node is not JsonObject obj) yield break;
        if ((string?)obj["type"] == "Sequence" && obj[listKey] is JsonArray items)
        {
            foreach (var item in items) if (item is JsonObject o) yield return o;
        }
        else yield return obj;
    }

    public static HfTokenizer FromFile(string path)
    {
        var root = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? throw new PhotoLibraryException("Invalid tokenizer.json");
        return new HfTokenizer(root);
    }

    public Encoding Encode(string text)
    {
        var ids = new List<long>();
        foreach (var id in _prefixIds) ids.Add(id);
        foreach (var (segment, addedId) in SplitAddedTokens(text))
        {
            if (addedId is { } special) ids.Add(special);
            else if (_modelType == "BPE") EncodeBpe(segment, ids);
            else EncodeWordPiece(segment, ids);
        }
        foreach (var id in _suffixIds) ids.Add(id);
        if (_maxLength is { } max && ids.Count > max)
        {
            var truncated = ids.Take(max - _suffixIds.Length).ToList();
            truncated.AddRange(_suffixIds.Select(i => (long)i));
            ids = truncated;
        }
        return new Encoding(ids.ToArray(), Enumerable.Repeat(1L, ids.Count).ToArray());
    }

    IEnumerable<(string Segment, int? Id)> SplitAddedTokens(string text)
    {
        int start = 0, i = 0;
        while (i < text.Length && _addedTokens.Count > 0)
        {
            var match = _addedTokens.FirstOrDefault(t => string.CompareOrdinal(text, i, t.Content, 0, t.Content.Length) == 0);
            if (match.Content is null)
            {
                i++;
                continue;
            }
            if (i > start) yield return (text[start..i], null);
            yield return (match.Content, match.Id);
            i += match.Content.Length;
            start = i;
        }
        if (start < text.Length) yield return (text[start..], null);
    }

    // ------------------------------------------------------------------------------------
    // Byte-level BPE (CLIP)
    // ------------------------------------------------------------------------------------

    void EncodeBpe(string text, List<long> ids)
    {
        if (_nfc) text = text.Normalize(NormalizationForm.FormC);
        if (_collapseWhitespace) text = Regex.Replace(text, @"\s+", " ");
        if (_lowercase) text = text.ToLowerInvariant();

        IEnumerable<string> pieces = _splitRegex is not null
            ? _splitRegex.Matches(text).Select(m => m.Value)
            : text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (var piece in pieces)
        {
            var mapped = new StringBuilder();
            foreach (var b in System.Text.Encoding.UTF8.GetBytes(piece)) mapped.Append(ByteToUnicode[b]);
            foreach (var token in Bpe(mapped.ToString()))
            {
                if (_vocab.TryGetValue(token, out var id)) ids.Add(id);
                else if (_unkId is { } unk) ids.Add(unk);
            }
        }
    }

    List<string> Bpe(string word)
    {
        if (_bpeCache.TryGetValue(word, out var cached)) return cached;
        var symbols = new List<string>();
        var elements = StringInfo.GetTextElementEnumerator(word);
        while (elements.MoveNext()) symbols.Add(elements.GetTextElement());
        if (symbols.Count == 0) return symbols;
        if (_endOfWordSuffix.Length > 0) symbols[^1] += _endOfWordSuffix;

        while (symbols.Count > 1)
        {
            int bestRank = int.MaxValue, bestIndex = -1;
            for (int i = 0; i < symbols.Count - 1; i++)
            {
                if (_merges.TryGetValue((symbols[i], symbols[i + 1]), out var rank) && rank < bestRank)
                {
                    bestRank = rank;
                    bestIndex = i;
                }
            }
            if (bestIndex < 0) break;
            var (first, second) = (symbols[bestIndex], symbols[bestIndex + 1]);
            var merged = new List<string>(symbols.Count);
            for (int i = 0; i < symbols.Count; i++)
            {
                if (i < symbols.Count - 1 && symbols[i] == first && symbols[i + 1] == second)
                {
                    merged.Add(first + second);
                    i++;
                }
                else merged.Add(symbols[i]);
            }
            symbols = merged;
        }
        if (_bpeCache.Count < 10_000) _bpeCache[word] = symbols;
        return symbols;
    }

    // ------------------------------------------------------------------------------------
    // WordPiece (BERT)
    // ------------------------------------------------------------------------------------

    static bool IsChinese(int cp) =>
        cp is >= 0x4E00 and <= 0x9FFF or >= 0x3400 and <= 0x4DBF or >= 0x20000 and <= 0x2A6DF or >= 0x2A700 and <= 0x2B73F
            or >= 0x2B740 and <= 0x2B81F or >= 0x2B820 and <= 0x2CEAF or >= 0xF900 and <= 0xFAFF or >= 0x2F800 and <= 0x2FA1F;

    static bool IsBertPunctuation(Rune r)
    {
        int cp = r.Value;
        if (cp is >= 33 and <= 47 or >= 58 and <= 64 or >= 91 and <= 96 or >= 123 and <= 126) return true;
        return Rune.GetUnicodeCategory(r) is UnicodeCategory.ConnectorPunctuation or UnicodeCategory.DashPunctuation
            or UnicodeCategory.OpenPunctuation or UnicodeCategory.ClosePunctuation or UnicodeCategory.InitialQuotePunctuation
            or UnicodeCategory.FinalQuotePunctuation or UnicodeCategory.OtherPunctuation;
    }

    string BertNormalize(string text)
    {
        var sb = new StringBuilder(text.Length);
        foreach (var r in text.EnumerateRunes())
        {
            int cp = r.Value;
            if (cp == 0 || cp == 0xFFFD || (Rune.IsControl(r) && cp is not ('\t' or '\n' or '\r'))) continue;
            if (Rune.IsWhiteSpace(r)) { sb.Append(' '); continue; }
            if (_handleChineseChars && IsChinese(cp)) { sb.Append(' ').Append(r.ToString()).Append(' '); continue; }
            sb.Append(r.ToString());
        }
        var s = sb.ToString();
        if (_bertStripAccents)
        {
            s = s.Normalize(NormalizationForm.FormD);
            s = new string(s.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray());
        }
        if (_lowercase) s = s.ToLowerInvariant();
        return s;
    }

    void EncodeWordPiece(string text, List<long> ids)
    {
        if (_bertNormalizer) text = BertNormalize(text);
        else
        {
            if (_nfc) text = text.Normalize(NormalizationForm.FormC);
            if (_lowercase) text = text.ToLowerInvariant();
        }
        // BertPreTokenizer: split on whitespace, then isolate punctuation.
        foreach (var chunk in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
        {
            var word = new StringBuilder();
            foreach (var r in chunk.EnumerateRunes())
            {
                if (IsBertPunctuation(r))
                {
                    if (word.Length > 0) { WordPiece(word.ToString(), ids); word.Clear(); }
                    WordPiece(r.ToString(), ids);
                }
                else word.Append(r.ToString());
            }
            if (word.Length > 0) WordPiece(word.ToString(), ids);
        }
    }

    void WordPiece(string word, List<long> ids)
    {
        if (word.Length > _maxInputCharsPerWord)
        {
            if (_unkId is { } u) ids.Add(u);
            return;
        }
        var pieces = new List<int>();
        int start = 0;
        while (start < word.Length)
        {
            int end = word.Length;
            int? found = null;
            while (start < end)
            {
                var sub = word[start..end];
                if (start > 0) sub = _continuingSubwordPrefix + sub;
                if (_vocab.TryGetValue(sub, out var id)) { found = id; break; }
                end--;
                if (end > start && char.IsLowSurrogate(word[end])) end--;
            }
            if (found is null)
            {
                if (_unkId is { } u) ids.Add(u);
                return;
            }
            pieces.Add(found.Value);
            start = end;
        }
        foreach (var p in pieces) ids.Add(p);
    }
}
