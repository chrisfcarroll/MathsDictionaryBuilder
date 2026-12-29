using System.Text;
using System.Text.Json;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

/// <summary>
/// AOT-safe HuggingFace <c>tokenizer.json</c> encoder supporting special added tokens (e.g. <c>&lt;&lt;LABEL&gt;&gt;</c>, <c>&lt;&lt;SEP&gt;&gt;</c>),
/// byte-level BPE (ModernBERT / RoBERTa), and WordPiece fallback.
/// </summary>
public sealed class HuggingFaceBpeTokenizer
{
    private readonly Dictionary<string, int> _vocab;
    private readonly Dictionary<(string Left, string Right), int> _mergeRanks;
    private readonly List<(string Token, int Id)> _addedTokensOrdered;
    private readonly bool _isByteLevelBpe;
    private readonly int _unkId;
    private readonly int? _clsId;
    private readonly int? _sepId;

    private static readonly Dictionary<byte, char> ByteToUnicodeMap = BuildByteToUnicodeMap();

    private HuggingFaceBpeTokenizer(
        Dictionary<string, int> vocab,
        Dictionary<(string, string), int> mergeRanks,
        List<(string, int)> addedTokensOrdered,
        bool isByteLevelBpe,
        int unkId,
        int? clsId,
        int? sepId)
    {
        _vocab = vocab;
        _mergeRanks = mergeRanks;
        _addedTokensOrdered = addedTokensOrdered;
        _isByteLevelBpe = isByteLevelBpe;
        _unkId = unkId;
        _clsId = clsId;
        _sepId = sepId;
    }

    public static HuggingFaceBpeTokenizer LoadFromFile(string tokenizerJsonPath) =>
        LoadFromJson(File.ReadAllText(tokenizerJsonPath));

    public static HuggingFaceBpeTokenizer LoadFromJson(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var vocab = new Dictionary<string, int>(StringComparer.Ordinal);
        var mergeRanks = new Dictionary<(string, string), int>();
        var addedTokens = new List<(string Token, int Id)>();
        var isByteLevel = false;

        if (root.TryGetProperty("pre_tokenizer", out var preTok) &&
            preTok.ToString().Contains("ByteLevel", StringComparison.OrdinalIgnoreCase))
        {
            isByteLevel = true;
        }

        if (root.TryGetProperty("added_tokens", out var addedElem) && addedElem.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in addedElem.EnumerateArray())
            {
                if (item.TryGetProperty("content", out var contentElem) &&
                    item.TryGetProperty("id", out var idElem))
                {
                    var content = contentElem.GetString();
                    var id = idElem.GetInt32();
                    if (!string.IsNullOrEmpty(content))
                    {
                        vocab[content] = id;
                        // Keep control/marker added tokens for exact splitting (skip whitespace padding tokens)
                        if (!string.IsNullOrWhiteSpace(content))
                        {
                            addedTokens.Add((content, id));
                        }
                    }
                }
            }
        }

        addedTokens.Sort((a, b) => b.Token.Length.CompareTo(a.Token.Length));

        if (root.TryGetProperty("model", out var modelElem))
        {
            if (modelElem.TryGetProperty("vocab", out var vocabElem))
            {
                if (vocabElem.ValueKind == JsonValueKind.Object)
                {
                    foreach (var prop in vocabElem.EnumerateObject())
                    {
                        vocab[prop.Name] = prop.Value.GetInt32();
                    }
                }
                else if (vocabElem.ValueKind == JsonValueKind.Array)
                {
                    var idx = 0;
                    foreach (var entry in vocabElem.EnumerateArray())
                    {
                        if (entry.ValueKind == JsonValueKind.Array && entry.GetArrayLength() > 0)
                        {
                            var piece = entry[0].GetString();
                            if (piece is not null)
                            {
                                vocab[piece] = idx;
                            }
                        }

                        idx++;
                    }
                }
            }

            if (modelElem.TryGetProperty("merges", out var mergesElem) && mergesElem.ValueKind == JsonValueKind.Array)
            {
                var rank = 0;
                foreach (var entry in mergesElem.EnumerateArray())
                {
                    string? left = null;
                    string? right = null;
                    if (entry.ValueKind == JsonValueKind.String)
                    {
                        var pair = entry.GetString();
                        var space = pair?.IndexOf(' ') ?? -1;
                        if (pair is not null && space > 0 && space + 1 < pair.Length)
                        {
                            left = pair[..space];
                            right = pair[(space + 1)..];
                        }
                    }
                    else if (entry.ValueKind == JsonValueKind.Array && entry.GetArrayLength() == 2)
                    {
                        left = entry[0].GetString();
                        right = entry[1].GetString();
                    }

                    if (left is not null && right is not null)
                    {
                        mergeRanks[(left, right)] = rank++;
                    }
                }
            }
        }

        int unkId = TryFindTokenId(vocab, "[UNK]", "<unk>", "<|unk|>") ?? 0;
        int? clsId = TryFindTokenId(vocab, "[CLS]", "<s>", "<|begin_of_text|>");
        int? sepId = TryFindTokenId(vocab, "[SEP]", "</s>", "<|end_of_text|>");

        return new HuggingFaceBpeTokenizer(vocab, mergeRanks, addedTokens, isByteLevel, unkId, clsId, sepId);
    }

    public long[] Encode(string text, int maxTokens = 512, bool addSpecialTokens = true)
    {
        var ids = new List<long>(Math.Min(maxTokens, 256));
        if (addSpecialTokens && _clsId.HasValue)
        {
            ids.Add(_clsId.Value);
        }

        var reserveTail = addSpecialTokens && _sepId.HasValue ? 1 : 0;
        var limit = Math.Max(1, maxTokens - reserveTail);

        var pos = 0;
        while (pos < text.Length && ids.Count < limit)
        {
            var matchedAdded = false;
            foreach (var (token, id) in _addedTokensOrdered)
            {
                if (pos + token.Length <= text.Length &&
                    text.AsSpan(pos, token.Length).Equals(token, StringComparison.Ordinal))
                {
                    ids.Add(id);
                    pos += token.Length;
                    matchedAdded = true;
                    break;
                }
            }

            if (matchedAdded)
            {
                continue;
            }

            var nextAddedPos = FindNextAddedTokenPos(text, pos);
            var chunk = text[pos..nextAddedPos];
            EncodePlainChunk(chunk, ids, limit);
            pos = nextAddedPos;
        }

        if (addSpecialTokens && _sepId.HasValue)
        {
            ids.Add(_sepId.Value);
        }

        return [.. ids];
    }

    private int FindNextAddedTokenPos(string text, int start)
    {
        var best = text.Length;
        foreach (var (token, _) in _addedTokensOrdered)
        {
            var idx = text.IndexOf(token, start, StringComparison.Ordinal);
            if (idx >= start && idx < best)
            {
                best = idx;
            }
        }

        return best;
    }

    private void EncodePlainChunk(string chunk, List<long> output, int limit)
    {
        if (string.IsNullOrEmpty(chunk))
        {
            return;
        }

        var words = SplitPreTokens(chunk);
        foreach (var word in words)
        {
            if (output.Count >= limit)
            {
                break;
            }

            if (_mergeRanks.Count > 0)
            {
                var transformed = _isByteLevelBpe ? ToByteLevelString(word) : word;
                foreach (var piece in ApplyBpe(transformed))
                {
                    if (output.Count >= limit)
                    {
                        break;
                    }

                    output.Add(_vocab.TryGetValue(piece, out var id) ? id : _unkId);
                }
            }
            else
            {
                EncodeGreedyWordPiece(word.Trim(), output, limit);
            }
        }
    }

    private List<string> ApplyBpe(string token)
    {
        if (_vocab.ContainsKey(token))
        {
            return [token];
        }

        var symbols = new List<string>(token.Length);
        foreach (var ch in token)
        {
            symbols.Add(ch.ToString());
        }

        while (symbols.Count > 1)
        {
            var bestRank = int.MaxValue;
            var bestIdx = -1;

            for (var i = 0; i < symbols.Count - 1; i++)
            {
                if (_mergeRanks.TryGetValue((symbols[i], symbols[i + 1]), out var rank) && rank < bestRank)
                {
                    bestRank = rank;
                    bestIdx = i;
                }
            }

            if (bestIdx < 0)
            {
                break;
            }

            symbols[bestIdx] = symbols[bestIdx] + symbols[bestIdx + 1];
            symbols.RemoveAt(bestIdx + 1);
        }

        return symbols;
    }

    private void EncodeGreedyWordPiece(string word, List<long> output, int limit)
    {
        if (string.IsNullOrEmpty(word))
        {
            return;
        }

        // Handle SentencePiece style leading underscore if present in vocab
        var spCandidate = "\u2581" + word;
        if (_vocab.TryGetValue(spCandidate, out var spId))
        {
            output.Add(spId);
            return;
        }

        var start = 0;
        while (start < word.Length && output.Count < limit)
        {
            var end = word.Length;
            var matched = false;
            while (end > start)
            {
                var sub = word[start..end];
                var candidate = start == 0 ? sub : "##" + sub;
                if (_vocab.TryGetValue(candidate, out var id) ||
                    (start == 0 && _vocab.TryGetValue("\u2581" + sub, out id)))
                {
                    output.Add(id);
                    start = end;
                    matched = true;
                    break;
                }

                end--;
            }

            if (!matched)
            {
                output.Add(_unkId);
                break;
            }
        }
    }

    private static List<string> SplitPreTokens(string text)
    {
        var list = new List<string>();
        var sb = new StringBuilder();
        var i = 0;
        while (i < text.Length)
        {
            sb.Clear();
            // Include leading space with the following word (standard GPT-2 / ModernBERT ByteLevel pre-tokenization)
            if (text[i] == ' ')
            {
                sb.Append(text[i++]);
            }

            if (i < text.Length && char.IsLetterOrDigit(text[i]))
            {
                while (i < text.Length && char.IsLetterOrDigit(text[i]))
                {
                    sb.Append(text[i++]);
                }
            }
            else if (i < text.Length)
            {
                sb.Append(text[i++]);
            }

            if (sb.Length > 0)
            {
                list.Add(sb.ToString());
            }
        }

        return list;
    }

    private static string ToByteLevelString(string input)
    {
        var bytes = Encoding.UTF8.GetBytes(input);
        var chars = new char[bytes.Length];
        for (var i = 0; i < bytes.Length; i++)
        {
            chars[i] = ByteToUnicodeMap[bytes[i]];
        }

        return new string(chars);
    }

    private static Dictionary<byte, char> BuildByteToUnicodeMap()
    {
        var map = new Dictionary<byte, char>(256);
        var bs = new List<int>(256);
        for (int b = '!'; b <= '~'; b++) bs.Add(b);
        for (int b = '¡'; b <= '¬'; b++) bs.Add(b);
        for (int b = '®'; b <= 'ÿ'; b++) bs.Add(b);

        var cs = new List<int>(bs);
        var n = 0;
        for (var b = 0; b < 256; b++)
        {
            if (!bs.Contains(b))
            {
                bs.Add(b);
                cs.Add(256 + n);
                n++;
            }
        }

        for (var i = 0; i < bs.Count; i++)
        {
            map[(byte)bs[i]] = (char)cs[i];
        }

        return map;
    }

    private static int? TryFindTokenId(Dictionary<string, int> vocab, params string[] candidates)
    {
        foreach (var c in candidates)
        {
            if (vocab.TryGetValue(c, out var id))
            {
                return id;
            }
        }

        return null;
    }
}
