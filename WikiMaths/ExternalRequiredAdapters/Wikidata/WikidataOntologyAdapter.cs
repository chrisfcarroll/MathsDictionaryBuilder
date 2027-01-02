using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Wikidata;

/// <summary>
/// NativeAOT-safe adapter fetching batched CC0 Wikidata <c>P31</c>/<c>P279</c>/<c>P106</c> claims
/// from <c>wbgetentities</c>. Caches results in memory and fails open on transient errors.
/// </summary>
public sealed class WikidataOntologyAdapter : IWikidataOntologyGateway, IDisposable
{
    private const int MaxBatchSize = 50;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string _apiBaseUrl;
    private readonly ILogger _logger;
    private readonly ConcurrentDictionary<string, WikidataEntityOntology> _byQidCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, WikidataEntityOntology> _byTitleCache = new(StringComparer.OrdinalIgnoreCase);

    public WikidataOntologyAdapter(
        WikipediaConfig config,
        ILogger logger,
        HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        _apiBaseUrl = string.IsNullOrWhiteSpace(config.WikidataApiBaseUrl)
            ? "https://www.wikidata.org/w/api.php"
            : config.WikidataApiBaseUrl;
        _logger = logger;

        if (httpClient is not null)
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            var handler = new HttpClientHandler
            {
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            _ownsHttpClient = true;
        }

        var userAgent = string.IsNullOrWhiteSpace(config.UserAgent)
            ? "WikiMaths/1.0 (+https://github.com/chrisfcarroll/MathsDictionaryBuilder)"
            : config.UserAgent;

        if (!_httpClient.DefaultRequestHeaders.Contains("User-Agent"))
        {
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        }
    }

    public async Task<IReadOnlyDictionary<string, WikidataEntityOntology>> FetchByQidsAsync(
        IReadOnlyList<string> qids,
        CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();

        foreach (var raw in qids)
        {
            var qid = raw?.Trim();
            if (string.IsNullOrWhiteSpace(qid))
            {
                continue;
            }

            if (_byQidCache.TryGetValue(qid, out var cached))
            {
                results[qid] = cached;
            }
            else if (!missing.Contains(qid, StringComparer.OrdinalIgnoreCase))
            {
                missing.Add(qid);
            }
        }

        for (var offset = 0; offset < missing.Count; offset += MaxBatchSize)
        {
            var batch = missing.Skip(offset).Take(MaxBatchSize).ToList();
            var idsParam = Uri.EscapeDataString(string.Join('|', batch));
            var url = $"{_apiBaseUrl}?action=wbgetentities&ids={idsParam}&props=claims&format=json";

            try
            {
                using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.Warning(
                        "Wikidata QID lookup returned non-success status; continuing without Wikidata enrichment. StatusCode={StatusCode}, BatchCount={BatchCount}",
                        (int)response.StatusCode,
                        batch.Count);
                    continue;
                }

                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                foreach (var (qid, ontology) in ParseEntitiesByQid(json))
                {
                    _byQidCache[qid] = ontology;
                    results[qid] = ontology;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Warning(
                    ex,
                    "Wikidata QID lookup failed; continuing without Wikidata enrichment. BatchCount={BatchCount}",
                    batch.Count);
            }
        }

        return results;
    }

    public async Task<IReadOnlyDictionary<string, WikidataEntityOntology>> FetchByWikipediaTitlesAsync(
        IReadOnlyList<string> wikipediaTitles,
        CancellationToken cancellationToken = default)
    {
        var results = new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();

        foreach (var raw in wikipediaTitles)
        {
            var norm = MathsTerm.NormalizeKey(raw);
            if (string.IsNullOrWhiteSpace(norm))
            {
                continue;
            }

            if (_byTitleCache.TryGetValue(norm, out var cached))
            {
                results[norm] = cached;
            }
            else if (!missing.Contains(norm, StringComparer.OrdinalIgnoreCase))
            {
                missing.Add(norm);
            }
        }

        for (var offset = 0; offset < missing.Count; offset += MaxBatchSize)
        {
            var batch = missing.Skip(offset).Take(MaxBatchSize).ToList();
            var titlesParam = Uri.EscapeDataString(string.Join('|', batch.Select(t => t.Replace(' ', '_'))));
            var url = $"{_apiBaseUrl}?action=wbgetentities&sites=enwiki&titles={titlesParam}&props=claims|sitelinks&sitefilter=enwiki&format=json";

            try
            {
                using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.Warning(
                        "Wikidata title batch lookup returned non-success status; continuing without Wikidata enrichment. StatusCode={StatusCode}, BatchCount={BatchCount}",
                        (int)response.StatusCode,
                        batch.Count);
                    continue;
                }

                var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
                foreach (var (title, ontology) in ParseEntitiesByEnwikiTitle(json))
                {
                    _byQidCache[ontology.Qid] = ontology;
                    _byTitleCache[title] = ontology;
                    results[title] = ontology;
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.Warning(
                    ex,
                    "Wikidata title batch lookup failed; continuing without Wikidata enrichment. BatchCount={BatchCount}",
                    batch.Count);
            }
        }

        return results;
    }

    public static IReadOnlyDictionary<string, WikidataEntityOntology> ParseEntitiesByQid(string json)
    {
        var results = new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("entities", out var entities) || entities.ValueKind != JsonValueKind.Object)
        {
            return results;
        }

        foreach (var prop in entities.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object || prop.Value.TryGetProperty("missing", out _))
            {
                continue;
            }

            var qid = prop.Value.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                ? idEl.GetString() ?? prop.Name
                : prop.Name;
            if (!qid.StartsWith('Q'))
            {
                continue;
            }

            results[qid] = ParseSingleEntity(qid, prop.Value);
        }

        return results;
    }

    public static IReadOnlyDictionary<string, WikidataEntityOntology> ParseEntitiesByEnwikiTitle(string json)
    {
        var results = new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("entities", out var entities) || entities.ValueKind != JsonValueKind.Object)
        {
            return results;
        }

        foreach (var prop in entities.EnumerateObject())
        {
            if (prop.Value.ValueKind != JsonValueKind.Object || prop.Value.TryGetProperty("missing", out _))
            {
                continue;
            }

            var qid = prop.Value.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                ? idEl.GetString() ?? prop.Name
                : prop.Name;
            if (!qid.StartsWith('Q'))
            {
                continue;
            }

            if (!prop.Value.TryGetProperty("sitelinks", out var sitelinks) ||
                !sitelinks.TryGetProperty("enwiki", out var enwiki) ||
                !enwiki.TryGetProperty("title", out var titleEl) ||
                titleEl.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var title = MathsTerm.NormalizeKey(titleEl.GetString() ?? string.Empty);
            if (!string.IsNullOrWhiteSpace(title))
            {
                results[title] = ParseSingleEntity(qid, prop.Value);
            }
        }

        return results;
    }

    private static WikidataEntityOntology ParseSingleEntity(string qid, JsonElement entityEl)
    {
        var p31 = ExtractClaimEntityIds(entityEl, "P31");
        var p279 = ExtractClaimEntityIds(entityEl, "P279");
        var p106 = ExtractClaimEntityIds(entityEl, "P106");
        return new WikidataEntityOntology(qid, p31, p279, p106);
    }

    private static IReadOnlyList<string> ExtractClaimEntityIds(JsonElement entityEl, string propertyId)
    {
        if (!entityEl.TryGetProperty("claims", out var claims) ||
            claims.ValueKind != JsonValueKind.Object ||
            !claims.TryGetProperty(propertyId, out var statements) ||
            statements.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var ids = new List<string>();
        foreach (var stmt in statements.EnumerateArray())
        {
            if (stmt.TryGetProperty("mainsnak", out var snak) &&
                snak.TryGetProperty("datavalue", out var dv) &&
                dv.TryGetProperty("value", out var val) &&
                val.ValueKind == JsonValueKind.Object &&
                val.TryGetProperty("id", out var idEl) &&
                idEl.ValueKind == JsonValueKind.String)
            {
                var id = idEl.GetString();
                if (!string.IsNullOrWhiteSpace(id) && !ids.Contains(id, StringComparer.OrdinalIgnoreCase))
                {
                    ids.Add(id);
                }
            }
        }

        return ids;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
