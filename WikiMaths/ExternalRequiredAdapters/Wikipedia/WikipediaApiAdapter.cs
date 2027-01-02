using System.Net;
using System.Text.Json;
using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Wikipedia;

public sealed class WikipediaApiAdapter : IWikipediaGateway, IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly string _apiBaseUrl;
    private readonly IRateLimiter _rateLimiter;
    private readonly ILogger _logger;
    private const int MaxRetries = 3;

    public WikipediaApiAdapter(
        WikipediaConfig config,
        IRateLimiter rateLimiter,
        ILogger logger,
        HttpClient? httpClient = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        _apiBaseUrl = string.IsNullOrWhiteSpace(config.BaseUrl)
            ? "https://en.wikipedia.org/w/api.php"
            : config.BaseUrl;
        _rateLimiter = rateLimiter;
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
                UseCookies = true,
                CookieContainer = new CookieContainer(),
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
            };
            _httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(30)
            };
            _ownsHttpClient = true;
        }

        var userAgent = string.IsNullOrWhiteSpace(config.UserAgent)
            ? "WikiMaths/1.0 (+https://github.com/local/WikiMaths)"
            : config.UserAgent;

        if (!_httpClient.DefaultRequestHeaders.Contains("User-Agent"))
        {
            _httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", userAgent);
        }
    }

    public async Task AuthenticateAsync(
        WikipediaCredentials credentials,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(credentials);
        if (!credentials.HasCredentials)
        {
            return;
        }

        await _rateLimiter.WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
        var tokenUrl = $"{_apiBaseUrl}?action=query&meta=tokens&type=login&format=json&formatversion=2";
        using var tokenResp = await _httpClient.GetAsync(tokenUrl, cancellationToken).ConfigureAwait(false);
        tokenResp.EnsureSuccessStatusCode();

        var tokenJson = await tokenResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var tokenPayload = JsonSerializer.Deserialize(tokenJson, AdapterJsonContext.Default.LoginTokenResponse);
        var loginToken = tokenPayload?.Query?.Tokens?.LoginToken;

        if (string.IsNullOrWhiteSpace(loginToken))
        {
            _logger.Error(
                "Wikipedia login token request returned no token. ApiBaseUrl={ApiBaseUrl}, Username={Username}, ErrorCode={ErrorCode}, ErrorInfo={ErrorInfo}",
                _apiBaseUrl,
                credentials.Username,
                tokenPayload?.Error?.Code,
                tokenPayload?.Error?.Info);
            throw new InvalidOperationException("Failed to obtain MediaWiki login token.");
        }

        await _rateLimiter.WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
        using var content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>("action", "login"),
            new KeyValuePair<string, string>("lgname", credentials.Username!),
            new KeyValuePair<string, string>("lgpassword", credentials.Password!),
            new KeyValuePair<string, string>("lgtoken", loginToken),
            new KeyValuePair<string, string>("format", "json"),
            new KeyValuePair<string, string>("formatversion", "2")
        ]);

        using var loginResp = await _httpClient.PostAsync(_apiBaseUrl, content, cancellationToken).ConfigureAwait(false);
        loginResp.EnsureSuccessStatusCode();

        var loginJson = await loginResp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var loginPayload = JsonSerializer.Deserialize(loginJson, AdapterJsonContext.Default.LoginActionResponse);

        var result = loginPayload?.Login?.Result;
        if (!string.Equals(result, "Success", StringComparison.OrdinalIgnoreCase))
        {
            _logger.Error(
                "Wikipedia authentication failed. ApiBaseUrl={ApiBaseUrl}, Username={Username}, Result={Result}, Reason={Reason}, ErrorCode={ErrorCode}",
                _apiBaseUrl,
                credentials.Username,
                result,
                loginPayload?.Login?.Reason,
                loginPayload?.Error?.Code);
            throw new InvalidOperationException(
                $"Wikipedia login failed for user '{credentials.Username}': {result} ({loginPayload?.Login?.Reason ?? loginPayload?.Error?.Info})");
        }
    }

    public async Task<WikipediaPageContent?> FetchPageAsync(
        string pageTitle,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);

        var encodedTitle = Uri.EscapeDataString(pageTitle.Trim());
        var url = $"{_apiBaseUrl}?action=parse&page={encodedTitle}&prop=text|sections|categories|displaytitle|links|properties&disableeditsection=1&disabletoc=1&redirects=1&format=json&formatversion=2";

        for (var attempt = 1; attempt <= MaxRetries; attempt++)
        {
            using var response = await _httpClient.GetAsync(url, cancellationToken).ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.TooManyRequests ||
                (int)response.StatusCode == 503)
            {
                var retryAfter = ExtractRetryAfterDelay(response) ?? TimeSpan.FromSeconds(Math.Pow(2, attempt));
                _logger.Warning(
                    "Wikipedia rate limit or transient unavailability encountered. PageTitle={PageTitle}, StatusCode={StatusCode}, Attempt={Attempt}, RetryAfterSeconds={RetryAfterSeconds}",
                    pageTitle,
                    (int)response.StatusCode,
                    attempt,
                    retryAfter.TotalSeconds);

                _rateLimiter.NotifyRetryAfter(retryAfter);
                if (attempt == MaxRetries)
                {
                    response.EnsureSuccessStatusCode();
                }

                await _rateLimiter.WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
                continue;
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            return ParseMediaWikiJson(json, pageTitle, _logger);
        }

        return null;
    }

    public static WikipediaPageContent? ParseMediaWikiJson(
        string json,
        string requestedTitle,
        ILogger? logger = null)
    {
        var apiResp = JsonSerializer.Deserialize(json, AdapterJsonContext.Default.ParseApiResponse);
        if (apiResp is null)
        {
            return null;
        }

        if (apiResp.Error is not null)
        {
            if (string.Equals(apiResp.Error.Code, "missingtitle", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            logger?.Warning(
                "Wikipedia API returned error for page. RequestedTitle={RequestedTitle}, ErrorCode={ErrorCode}, ErrorInfo={ErrorInfo}",
                requestedTitle,
                apiResp.Error.Code,
                apiResp.Error.Info);
            return null;
        }

        var payload = apiResp.Parse;
        if (payload is null)
        {
            return null;
        }

        var sections = new List<WikipediaSection>();
        if (payload.Sections is not null)
        {
            foreach (var s in payload.Sections)
            {
                var idx = int.TryParse(s.Index, out var parsedIdx) ? parsedIdx : sections.Count + 1;
                var headingLvl = int.TryParse(s.Level, out var parsedLvl) ? parsedLvl : s.TocLevel + 1;
                sections.Add(new WikipediaSection(
                    Index: idx,
                    TocLevel: s.TocLevel,
                    HeadingLevel: headingLvl,
                    Number: s.Number ?? string.Empty,
                    Line: s.Line ?? string.Empty,
                    Anchor: s.Anchor ?? string.Empty));
            }
        }

        var categories = payload.Categories?
            .Where(c => !c.Hidden && !string.IsNullOrWhiteSpace(c.Category))
            .Select(c => c.Category!)
            .ToList() ?? [];

        var links = payload.Links?
            .Where(l => l.Namespace == 0 && l.Exists && !string.IsNullOrWhiteSpace(l.Title))
            .Select(l => l.Title!)
            .ToList() ?? [];

        var wikidataQid = TryReadStringProperty(payload.Properties, "wikibase_item");
        var shortDesc = TryReadStringProperty(payload.Properties, "wikibase-shortdesc");

        var canonicalTitle = MathsTerm.NormalizeKey(
            string.IsNullOrWhiteSpace(payload.Title) ? requestedTitle : payload.Title);

        return new WikipediaPageContent(
            PageId: payload.PageId,
            Title: canonicalTitle,
            DisplayTitle: payload.DisplayTitle ?? canonicalTitle,
            CanonicalUrl: MathsTerm.BuildWikipediaUrl(canonicalTitle),
            HtmlContent: payload.Text ?? string.Empty,
            Sections: sections,
            Categories: categories,
            InternalLinks: links,
            WikidataQid: wikidataQid,
            ShortDescription: shortDesc);
    }

    private static string? TryReadStringProperty(Dictionary<string, JsonElement>? props, string key)
    {
        if (props is null || !props.TryGetValue(key, out var el) || el.ValueKind != JsonValueKind.String)
        {
            return null;
        }

        var val = el.GetString()?.Trim();
        return string.IsNullOrWhiteSpace(val) ? null : val;
    }

    private static TimeSpan? ExtractRetryAfterDelay(HttpResponseMessage response)
    {
        var ra = response.Headers.RetryAfter;
        if (ra is null)
        {
            return null;
        }

        if (ra.Delta.HasValue)
        {
            return ra.Delta.Value;
        }

        if (ra.Date.HasValue)
        {
            var diff = ra.Date.Value - DateTimeOffset.UtcNow;
            return diff > TimeSpan.Zero ? diff : TimeSpan.FromSeconds(1);
        }

        return null;
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
