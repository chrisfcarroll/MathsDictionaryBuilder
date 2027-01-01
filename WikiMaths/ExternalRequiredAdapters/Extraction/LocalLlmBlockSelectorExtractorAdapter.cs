using System.Text;
using System.Text.Json;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Extraction;

/// <summary>
/// DOM-anchored Block-Selector extractor calling any local OpenAI-compatible SLM endpoint
/// (Ollama, llama-server, LM Studio). The model selects parsed block IDs and verified candidate
/// titles only, never generating prose or hyperlinks.
/// </summary>
public sealed class LocalLlmBlockSelectorExtractorAdapter : IPageContentExtractor, IDisposable
{
    private const string TermSelectionSystemPrompt = """
        You select parsed Wikipedia DOM block IDs for a mathematical dictionary.
        Respond with ONLY a JSON object using integer block IDs from the provided outline:
        {"informal_block_ids":[...],"formal_block_ids":[...],"axiom_block_ids":[...],"operation_block_ids":[...]}
        Rules:
        - informal_block_ids: intuitive/accessible explanation (usually lead paragraph; empty if none).
        - formal_block_ids: rigorous mathematical definition (include immediately following formula/list block if the intro ends with ':'). Empty for purely informal concepts.
        - axiom_block_ids: list or table blocks stating defining axioms/postulates (never include examples or consequences).
        - operation_block_ids: list/paragraph blocks defining operations on the term (never duplicate axiom blocks).
        - Only cite integer IDs shown as [B<id>]. Return empty arrays when a field does not exist.
        """;

    private const string PersonLinkFilterSystemPrompt = """
        You filter candidate Wikipedia links from a mathematician's biography to keep ONLY mathematical concepts, objects, structures, areas, theorems, conjectures, or mathematical works/publications.
        Exclude other people, family members, universities, institutions, prizes, awards, cities, countries, and non-mathematical topics.
        Respond with ONLY a JSON object: {"related_maths_titles":["..."]} containing exact strings from the provided candidate list.
        """;

    private readonly ExtractorConfig _config;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;

    public LocalLlmBlockSelectorExtractorAdapter(
        ExtractorConfig config,
        HttpClient? httpClient = null)
    {
        _config = config;
        if (httpClient is not null)
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(Math.Max(5, config.LocalLlmTimeoutSeconds))
            };
            _ownsHttpClient = true;
        }
    }

    public async Task<PageContentSelection?> SelectTermBlocksAsync(
        WikipediaPageContent page,
        TermKind kind,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(blocks);

        if (blocks.Count == 0)
        {
            return null;
        }

        var outline = BuildBlockOutline(page, kind, blocks, _config.MaxBlocksPerPage, _config.MaxCharsPerBlockPreview);
        var raw = await CallCompletionAsync(TermSelectionSystemPrompt, outline, cancellationToken).ConfigureAwait(false);
        return ParseBlockSelectionJson(raw, blocks.Count, $"LocalLlm({_config.LocalLlmModel})");
    }

    public async Task<IReadOnlyList<string>?> FilterPersonDomainLinksAsync(
        WikipediaPageContent page,
        IReadOnlyList<string> candidateTitles,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(candidateTitles);

        if (candidateTitles.Count == 0)
        {
            return [];
        }

        var sb = new StringBuilder();
        sb.Append("Person: ").AppendLine(page.Title);
        sb.AppendLine("Candidate Wikipedia links:");
        foreach (var title in candidateTitles)
        {
            sb.Append("- ").AppendLine(title);
        }

        var raw = await CallCompletionAsync(PersonLinkFilterSystemPrompt, sb.ToString(), cancellationToken).ConfigureAwait(false);
        return ParseFilteredLinksJson(raw, candidateTitles);
    }

    public static string BuildBlockOutline(
        WikipediaPageContent page,
        TermKind kind,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        int maxBlocks = 40,
        int maxCharsPerBlock = 320)
    {
        var sb = new StringBuilder(2048);
        sb.Append("Title: ").AppendLine(page.Title);
        sb.Append("TermKind: ").AppendLine(kind.ToString());
        sb.AppendLine("Blocks:");

        foreach (var blk in blocks.Take(Math.Max(1, maxBlocks)))
        {
            var preview = blk.Items.Count == 1
                ? blk.Items[0].PlainText
                : string.Join(" | ", blk.Items.Take(4).Select(i => i.PlainText));
            preview = preview.Replace('\n', ' ').Replace('\r', ' ');
            if (preview.Length > maxCharsPerBlock)
            {
                preview = preview[..maxCharsPerBlock] + "...";
            }

            sb.Append("[B").Append(blk.BlockId).Append("] (")
              .Append(blk.SectionPath).Append(" / ")
              .Append(blk.Kind);
            if (blk.Items.Count > 1)
            {
                sb.Append(", ").Append(blk.Items.Count).Append(" items");
            }

            sb.Append("): ").AppendLine(preview);
        }

        return sb.ToString();
    }

    public static PageContentSelection ParseBlockSelectionJson(
        string rawOutput,
        int blockCount,
        string extractorName)
    {
        var cleaned = ExtractJsonObject(rawOutput);
        var parsed = JsonSerializer.Deserialize(cleaned, AdapterJsonContext.Default.LlmBlockSelectionResult)
            ?? throw new InvalidOperationException($"Could not parse block selection from local LLM response: '{rawOutput}'.");

        var informal = SanitizeIds(parsed.InformalBlockIds, blockCount);
        var formal = SanitizeIds(parsed.FormalBlockIds, blockCount);
        var axioms = SanitizeIds(parsed.AxiomBlockIds, blockCount);
        var axiomSet = new HashSet<int>(axioms);
        var operations = SanitizeIds(parsed.OperationBlockIds, blockCount)
            .Where(id => !axiomSet.Contains(id))
            .ToList();

        return new PageContentSelection(informal, formal, axioms, operations, extractorName);
    }

    public static IReadOnlyList<string> ParseFilteredLinksJson(
        string rawOutput,
        IReadOnlyList<string> allowedCandidates)
    {
        var cleaned = ExtractJsonObject(rawOutput);
        var parsed = JsonSerializer.Deserialize(cleaned, AdapterJsonContext.Default.LlmLinkFilterResult)
            ?? throw new InvalidOperationException($"Could not parse link filter result from local LLM response: '{rawOutput}'.");

        // Enforce strict subset of verified candidate titles so hallucinated links can never enter person_relations
        var allowedMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var c in allowedCandidates)
        {
            var norm = MathsTerm.NormalizeKey(c);
            allowedMap.TryAdd(norm, norm);
        }

        var result = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (parsed.RelatedMathsTitles is not null)
        {
            foreach (var raw in parsed.RelatedMathsTitles)
            {
                var norm = MathsTerm.NormalizeKey(raw);
                if (allowedMap.TryGetValue(norm, out var canonical) && seen.Add(canonical))
                {
                    result.Add(canonical);
                }
            }
        }

        return result;
    }

    private async Task<string> CallCompletionAsync(
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        var request = new ChatCompletionRequest
        {
            Model = _config.LocalLlmModel,
            Temperature = 0.0,
            Messages =
            [
                new ChatMessageDto { Role = "system", Content = systemPrompt },
                new ChatMessageDto { Role = "user", Content = userPrompt }
            ]
        };

        var payloadJson = JsonSerializer.Serialize(request, AdapterJsonContext.Default.ChatCompletionRequest);
        using var content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
        using var resp = await _httpClient.PostAsync(_config.LocalLlmEndpoint, content, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        var responseJson = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var completion = JsonSerializer.Deserialize(responseJson, AdapterJsonContext.Default.ChatCompletionResponse);
        var messageContent = completion?.Choices?.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(messageContent))
        {
            throw new InvalidOperationException($"Local LLM '{_config.LocalLlmModel}' returned an empty extraction response.");
        }

        return messageContent;
    }

    private static List<int> SanitizeIds(List<int>? ids, int blockCount)
    {
        if (ids is null || ids.Count == 0)
        {
            return [];
        }

        var seen = new HashSet<int>();
        var result = new List<int>();
        foreach (var id in ids)
        {
            if (id >= 0 && id < blockCount && seen.Add(id))
            {
                result.Add(id);
            }
        }

        return result;
    }

    private static string ExtractJsonObject(string raw)
    {
        var trimmed = raw.Trim();
        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        return start >= 0 && end > start ? trimmed[start..(end + 1)] : trimmed;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
