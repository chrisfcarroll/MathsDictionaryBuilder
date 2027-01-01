using System.Net;
using System.Text;
using Serilog;
using Serilog.Core;
using WikiMaths.Cli;
using WikiMaths.Models;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class CliAndConfigTests
{
    [Fact]
    public void ConfigLoader_RejectsPlaintextPasswordInConfig()
    {
        var badJson = """
            {
              "wikipedia": {
                "username": "MathUser",
                "password": "my-secret-plaintext-password"
              }
            }
            """;

        var ex = Assert.Throws<PlaintextPasswordInConfigException>(() => ConfigLoader.LoadFromJson(badJson));
        Assert.Contains("wikipedia.password", ex.PropertyPath);
    }

    [Theory]
    [InlineData("""{"botPassword": "abc"}""")]
    [InlineData("""{"wikipedia": {"secret": "xyz"}}""")]
    [InlineData("""{"wikipedia": {"lgpassword": "xyz"}}""")]
    public void ConfigLoader_RejectsAllForbiddenPlaintextCredentialKeys(string json)
    {
        Assert.Throws<PlaintextPasswordInConfigException>(() => ConfigLoader.LoadFromJson(json));
    }

    [Fact]
    public void ConfigLoader_AllowsValidConfigWithUsernameOnlyAndWarningDefaultLogLevel()
    {
        var validJson = """
            {
              "wikipedia": {
                "username": "MathUser",
                "minRequestIntervalMs": 1200
              },
              "storage": {
                "database1Directory": "data",
                "database2Directory": "data2"
              },
              "logging": {
                "defaultLevel": "Warning"
              }
            }
            """;

        var cfg = ConfigLoader.LoadFromJson(validJson);
        Assert.Equal("MathUser", cfg.Wikipedia.Username);
        Assert.Equal(1200, cfg.Wikipedia.MinRequestIntervalMs);
        Assert.Equal("Warning", cfg.Logging.DefaultLevel);
    }

    [Fact]
    public void ConfigLoader_ResolvesDefaultDatabasePathsUnderPwdDataAndData2()
    {
        var pwd = Path.Combine(Path.GetTempPath(), "wikimaths_pwd_test");
        var db1 = ConfigLoader.ResolveDatabaseFilePath("data", "wikimaths.db", pwd);
        var db2 = ConfigLoader.ResolveDatabaseFilePath("data2", "wikimaths.db", pwd);

        Assert.Equal(Path.GetFullPath(Path.Combine(pwd, "data", "wikimaths.db")), db1);
        Assert.Equal(Path.GetFullPath(Path.Combine(pwd, "data2", "wikimaths.db")), db2);

        // Explicit .db file path is preserved as-is
        var custom = ConfigLoader.ResolveDatabaseFilePath("custom/my.db", "wikimaths.db", pwd);
        Assert.Equal(Path.GetFullPath(Path.Combine(pwd, "custom", "my.db")), custom);
    }

    [Fact]
    public void CliArguments_ParsesAllOptionsCorrectly()
    {
        var args = CliArguments.Parse(
        [
            "--config", "custom.json",
            "--username", "alice",
            "--password", "botpass",
            "--db1", "/tmp/d1",
            "--db2", "/tmp/d2",
            "--seed", "https://en.wikipedia.org/wiki/Mathematics#Areas_of_mathematics",
            "--max-terms", "25",
            "--max-depth", "3",
            "--rate-limit-ms", "500",
            "--extractor", "LocalLlm",
            "--log-level", "Error",
            "--stdout",
            "--reset-bookmark"
        ]);

        Assert.Equal("custom.json", args.ConfigPath);
        Assert.Equal("alice", args.Username);
        Assert.Equal("botpass", args.Password);
        Assert.Equal("/tmp/d1", args.Database1Path);
        Assert.Equal("/tmp/d2", args.Database2Path);
        Assert.Single(args.Seeds);
        Assert.Equal("Mathematics", args.Seeds[0].PageTitle);
        Assert.Equal("Areas_of_mathematics", args.Seeds[0].SectionAnchor);
        Assert.Equal(25, args.MaxTerms);
        Assert.Equal(3, args.MaxDepth);
        Assert.Equal(500, args.RateLimitMs);
        Assert.Equal("LocalLlm", args.ExtractorProvider);
        Assert.Equal("Error", args.LogLevel);
        Assert.True(args.UseStdout);
        Assert.True(args.ResetBookmark);
    }

    [Fact]
    public void WikipediaCredentials_ToString_NeverExposesPassword()
    {
        var creds = new WikipediaCredentials("alice", "super-secret-password");
        var text = creds.ToString();
        Assert.Contains("alice", text);
        Assert.DoesNotContain("super-secret-password", text);
    }

    [Fact]
    public void ConsoleProgressDisplay_RespectsMaxFiveLinesAndAddsBlankLineOnCtrlC()
    {
        var snapshot = new ScrapeProgressSnapshot(
            Status: "Running",
            AreasCovered: 7,
            QueuedAreas: 0,
            TermsCovered: 42,
            QueuedTerms: 118,
            CurrentlyScrapingTerms: ["Group (mathematics)", "Vector space", "Very long term name that should be truncated cleanly without wrapping to a sixth line"],
            LastSavedTitle: "Ring (mathematics)",
            Elapsed: TimeSpan.FromMinutes(2));

        var lines = ConsoleProgressDisplay.FormatLines(snapshot, maxWidth: 80);

        Assert.True(lines.Count <= ConsoleProgressDisplay.MaxDisplayLines);
        Assert.Equal(5, lines.Count);
        Assert.All(lines, l => Assert.True(l.Length <= 80, $"Line exceeded 80 chars: {l.Length}"));
        Assert.Contains(lines, l => l.Contains("Areas covered: 7") && l.Contains("Terms covered: 42"));
        Assert.Contains(lines, l => l.Contains("Group (mathematics)"));

        using var sw = new StringWriter();
        var display = new ConsoleProgressDisplay(sw, () => 80, useAnsiCursorRewrite: false);
        var cancelledSnap = snapshot with { Status = "Cancelled" };
        var summary = new DictionaryBuildSummary(7, 42, 118, 3, false, true, TimeSpan.FromMinutes(2));

        display.OnCancelled(summary, cancelledSnap);

        var output = sw.ToString();
        var expectedDoubleNewline = Environment.NewLine + Environment.NewLine;
        Assert.EndsWith(expectedDoubleNewline, output);
        Assert.Contains("Interrupted (Ctrl-C)", output);
    }

    [Fact]
    public async Task WikipediaApiAdapter_AuthenticatesAndRetriesHttp429UsingRetryAfter()
    {
        var requests = new List<string>();
        var parseAttempts = 0;

        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            requests.Add($"{req.Method} {url}");

            if (url.Contains("meta=tokens", StringComparison.Ordinal))
            {
                return JsonResponse("""{"query":{"tokens":{"logintoken":"tok123+\\"}}}""");
            }

            if (req.Method == HttpMethod.Post)
            {
                return JsonResponse("""{"login":{"result":"Success","lgusername":"WikiBot"}}""");
            }

            parseAttempts++;
            if (parseAttempts == 1)
            {
                var resp429 = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
                resp429.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(2));
                return resp429;
            }

            return JsonResponse("""{"parse":{"title":"Group (mathematics)","pageid":19447,"displaytitle":"Group (mathematics)","text":"<p>A group is a set.</p>","sections":[],"categories":[{"category":"Group_theory","hidden":false}],"links":[]}}""");
        });

        using var httpClient = new HttpClient(handler);
        var limiter = new RecordingRateLimiter();
        using var adapter = new WikipediaApiAdapter(new WikipediaConfig(), limiter, Logger.None, httpClient);

        await adapter.AuthenticateAsync(new WikipediaCredentials("WikiBot", "SecretPass"));
        var page = await adapter.FetchPageAsync("Group (mathematics)");

        Assert.NotNull(page);
        Assert.Equal("Group (mathematics)", page!.Title);
        Assert.Equal(2, parseAttempts);
        Assert.Contains(TimeSpan.FromSeconds(2), limiter.RetryAfterDelays);
    }

    private static HttpResponseMessage JsonResponse(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_responder(request));
    }
}
