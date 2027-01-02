using System.Text;
using Serilog;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.ExternalRequiredAdapters.Extraction;
using WikiMaths.ExternalRequiredAdapters.Logging;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Models;
using WikiMaths.Ports.Primary;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.Cli;

public static class Program
{
    public const string PasswordEnvironmentVariable = "WIKIMATHS_WIKIPEDIA_PASSWORD";

    public static async Task<int> Main(string[] args)
    {
        CliArguments cli;
        try
        {
            cli = CliArguments.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            Console.Error.WriteLine();
            Console.Error.WriteLine(CliArguments.UsageText);
            return 2;
        }

        if (cli.ShowHelp)
        {
            Console.WriteLine(CliArguments.UsageText);
            return 0;
        }

        var workingDirectory = Environment.CurrentDirectory;
        WikiMathsConfig config;
        try
        {
            config = LoadEffectiveConfig(cli, workingDirectory);
        }
        catch (PlaintextPasswordInConfigException ex)
        {
            Console.Error.WriteLine($"Security Error: {ex.Message}");
            return 3;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Configuration Error: {ex.Message}");
            return 3;
        }

        ApplyCliOverrides(cli, config);

        using var logger = SerilogConfigurationFactory.CreateRollingFileLogger(config.Logging, workingDirectory);

        var db1Path = ConfigLoader.ResolveDatabaseFilePath(
            cli.Database1Path ?? config.Storage.Database1Directory,
            config.Storage.DatabaseFileName,
            workingDirectory);
        var db2Path = ConfigLoader.ResolveDatabaseFilePath(
            cli.Database2Path ?? config.Storage.Database2Directory,
            config.Storage.DatabaseFileName,
            workingDirectory);

        var username = !string.IsNullOrWhiteSpace(cli.Username)
            ? cli.Username
            : config.Wikipedia.Username;
        var password = ResolvePassword(cli, username);
        var credentials = new WikipediaCredentials(username, password);

        var seeds = cli.Seeds.Count > 0
            ? cli.Seeds
            : config.Seeds.Count > 0
                ? config.Seeds.Select(s => s.ToDomain()).ToList()
                : [SeedPageFragment.DefaultAreasOfMathematics];

        var rateLimitMs = cli.RateLimitMs ?? config.Wikipedia.MinRequestIntervalMs;

        using var rateLimiter = new WikipediaRateLimiter(TimeSpan.FromMilliseconds(rateLimitMs));
        using var wikipedia = new WikipediaApiAdapter(config.Wikipedia, rateLimiter, logger);
        using var wikidata = config.Wikipedia.EnableWikidataOntology
            ? new WikiMaths.ExternalRequiredAdapters.Wikidata.WikidataOntologyAdapter(config.Wikipedia, logger)
            : null;
        await using var store = new DualSqliteMathsDictionaryAdapter(db1Path, db2Path, logger);

        var baseClassifier = new MathsTermClassifier();
        var pageClassifier = PageClassifierFactory.Create(config.Classifier, baseClassifier, workingDirectory, logger);
        var contentExtractor = PageContentExtractorFactory.Create(config.Extractor, logger);

        IProgressObserver observer = cli.UseStdout
            ? new StdoutProgressObserver(Console.Out)
            : new ConsoleProgressDisplay(Console.Out, useAnsiCursorRewrite: !Console.IsOutputRedirected);

        var areaExtractor = new MathsAreaExtractor(baseClassifier);
        var termExtractor = new MathsTermExtractor(baseClassifier);
        var entityExtractor = new DomainEntityExtractor(baseClassifier);

        IDictionaryBuilder builder = new DictionaryBuilderRole(
            wikipedia,
            store,
            rateLimiter,
            observer,
            pageClassifier,
            areaExtractor,
            termExtractor,
            entityExtractor,
            logger,
            contentExtractor,
            wikidata);

        using var cts = new CancellationTokenSource();
        ConsoleCancelEventHandler cancelHandler = (_, e) =>
        {
            // Keep process alive long enough to flush bookmark & render final console lines with blank line below
            e.Cancel = true;
            cts.Cancel();
        };

        Console.CancelKeyPress += cancelHandler;
        try
        {
            if (!string.IsNullOrWhiteSpace(cli.EvalBenchmarkPath))
            {
                return await RunGoldBenchmarkAsync(
                    cli.EvalBenchmarkPath,
                    cli.BenchmarkCacheDir ?? Path.Combine(workingDirectory, "data", "benchmark_cache"),
                    config.Wikipedia.EnableWikidataOntology,
                    wikipedia,
                    wikidata,
                    rateLimiter,
                    pageClassifier,
                    termExtractor,
                    contentExtractor,
                    cts.Token).ConfigureAwait(false);
            }

            var options = new DictionaryBuildOptions(
                Seeds: seeds,
                Credentials: credentials,
                MaxTerms: cli.MaxTerms,
                MaxDepth: cli.MaxDepth,
                ResetBookmark: cli.ResetBookmark,
                RecurseIntoOtherTopics: config.Crawl.RecurseIntoOtherTopics,
                RecurseIntoPeople: config.Crawl.RecurseIntoPeople,
                RecurseIntoPublications: config.Crawl.RecurseIntoPublications);

            var summary = await builder.BuildAsync(options, cts.Token).ConfigureAwait(false);
            return summary.WasCancelled ? 130 : 0;
        }
        catch (Exception ex)
        {
            logger.Fatal(
                ex,
                "Unhandled fatal error in WikiMaths CLI. Db1Path={Db1Path}, Db2Path={Db2Path}, Username={Username}",
                db1Path,
                db2Path,
                username);
            Console.Error.WriteLine($"Fatal error: {ex.Message}");
            return 1;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
            if (pageClassifier is IDisposable disposableClassifier)
            {
                disposableClassifier.Dispose();
            }

            if (contentExtractor is IDisposable disposableExtractor)
            {
                disposableExtractor.Dispose();
            }
        }
    }

    private static async Task<int> RunGoldBenchmarkAsync(
        string benchmarkPath,
        string cacheDir,
        bool includeWikidataOntology,
        IWikipediaGateway wikipedia,
        IWikidataOntologyGateway? wikidata,
        IRateLimiter rateLimiter,
        IPageClassifier pageClassifier,
        MathsTermExtractor termExtractor,
        IPageContentExtractor? contentExtractor,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(benchmarkPath))
        {
            Console.Error.WriteLine($"Benchmark file not found: {benchmarkPath}");
            return 2;
        }

        var suiteJson = await File.ReadAllTextAsync(benchmarkPath, cancellationToken).ConfigureAwait(false);
        var suite = System.Text.Json.JsonSerializer.Deserialize(suiteJson, AdapterJsonContext.Default.GoldBenchmarkSuite);
        if (suite is null || suite.Entries.Count == 0)
        {
            Console.Error.WriteLine($"Benchmark file contains no entries: {benchmarkPath}");
            return 2;
        }

        Directory.CreateDirectory(cacheDir);
        var pagesByTitle = new Dictionary<string, WikipediaPageContent>(StringComparer.OrdinalIgnoreCase);
        var missingQidPages = new List<(string Key, string CacheFile, WikipediaPageContent Page)>();
        var fetchedCount = 0;

        foreach (var entry in suite.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var normTitle = MathsTerm.NormalizeKey(entry.PageTitle);
            var cacheFile = Path.Combine(cacheDir, BuildSafeCacheFileName(normTitle) + ".json");

            WikipediaPageContent? page = null;
            if (File.Exists(cacheFile))
            {
                var cachedJson = await File.ReadAllTextAsync(cacheFile, cancellationToken).ConfigureAwait(false);
                var dto = System.Text.Json.JsonSerializer.Deserialize(cachedJson, AdapterJsonContext.Default.CachedBenchmarkPageDto);
                page = dto?.ToDomain(includeWikidataOntology);
            }

            if (page is null)
            {
                await rateLimiter.WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
                page = await wikipedia.FetchPageAsync(normTitle, cancellationToken).ConfigureAwait(false);
                if (page is null)
                {
                    Console.Error.WriteLine($"[WARN] Benchmark page not found on Wikipedia: {normTitle}");
                    continue;
                }

                fetchedCount++;
                Console.WriteLine($"[Cache] Fetched {fetchedCount}: {normTitle} (qid={page.WikidataQid ?? "none"})");
                missingQidPages.Add((normTitle, cacheFile, page));
            }
            else if (includeWikidataOntology && page.WikidataOntology is null && !string.IsNullOrWhiteSpace(page.WikidataQid))
            {
                missingQidPages.Add((normTitle, cacheFile, page));
            }

            pagesByTitle[normTitle] = page;
        }

        if (wikidata is not null && missingQidPages.Count > 0)
        {
            var qids = missingQidPages
                .Select(x => x.Page.WikidataQid)
                .Where(q => !string.IsNullOrWhiteSpace(q))
                .Select(q => q!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var ontologies = qids.Count > 0
                ? await wikidata.FetchByQidsAsync(qids, cancellationToken).ConfigureAwait(false)
                : new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);

            foreach (var (key, cacheFile, page) in missingQidPages)
            {
                var enriched = !string.IsNullOrWhiteSpace(page.WikidataQid) &&
                               ontologies.TryGetValue(page.WikidataQid, out var ont)
                    ? page with { WikidataOntology = ont }
                    : page;
                pagesByTitle[key] = includeWikidataOntology ? enriched : enriched with { WikidataOntology = null };

                var dto = CachedBenchmarkPageDto.FromDomain(enriched);
                var serialized = System.Text.Json.JsonSerializer.Serialize(dto, AdapterJsonContext.Default.CachedBenchmarkPageDto);
                await File.WriteAllTextAsync(cacheFile, serialized, cancellationToken).ConfigureAwait(false);
            }
        }
        else
        {
            foreach (var (_, cacheFile, page) in missingQidPages)
            {
                var dto = CachedBenchmarkPageDto.FromDomain(page);
                var serialized = System.Text.Json.JsonSerializer.Serialize(dto, AdapterJsonContext.Default.CachedBenchmarkPageDto);
                await File.WriteAllTextAsync(cacheFile, serialized, cancellationToken).ConfigureAwait(false);
            }
        }

        var evaluator = new GoldBenchmarkEvaluator(pageClassifier, termExtractor, contentExtractor);
        var report = await evaluator.EvaluateAsync(suite, pagesByTitle, cancellationToken).ConfigureAwait(false);
        Console.WriteLine(GoldBenchmarkEvaluator.FormatReport(report));
        return 0;
    }

    private static string BuildSafeCacheFileName(string title)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(title.Length);
        foreach (var ch in title)
        {
            sb.Append(ch == ' ' || invalid.Contains(ch) ? '_' : ch);
        }

        return sb.ToString();
    }

    private static void ApplyCliOverrides(CliArguments cli, WikiMathsConfig config)
    {
        if (!string.IsNullOrWhiteSpace(cli.LogLevel)) config.Logging.DefaultLevel = cli.LogLevel;
        if (!string.IsNullOrWhiteSpace(cli.LogPath)) config.Logging.LogFilePath = cli.LogPath;
        if (!string.IsNullOrWhiteSpace(cli.ClassifierProvider)) config.Classifier.Provider = cli.ClassifierProvider;
        if (!string.IsNullOrWhiteSpace(cli.ExtractorProvider)) config.Extractor.Provider = cli.ExtractorProvider;
        if (!string.IsNullOrWhiteSpace(cli.LocalLlmEndpoint))
        {
            config.Classifier.LocalLlmEndpoint = cli.LocalLlmEndpoint;
            config.Extractor.LocalLlmEndpoint = cli.LocalLlmEndpoint;
        }

        if (!string.IsNullOrWhiteSpace(cli.LocalLlmModel))
        {
            config.Classifier.LocalLlmModel = cli.LocalLlmModel;
            config.Extractor.LocalLlmModel = cli.LocalLlmModel;
        }

        if (!string.IsNullOrWhiteSpace(cli.OnnxModelPath)) config.Classifier.OnnxModelPath = cli.OnnxModelPath;
        if (cli.RecurseIntoOtherTopics.HasValue) config.Crawl.RecurseIntoOtherTopics = cli.RecurseIntoOtherTopics.Value;
        if (cli.DisableWikidata) config.Wikipedia.EnableWikidataOntology = false;
    }

    private static WikiMathsConfig LoadEffectiveConfig(CliArguments cli, string workingDirectory)
    {
        if (!string.IsNullOrWhiteSpace(cli.ConfigPath))
        {
            return ConfigLoader.LoadFromFile(cli.ConfigPath);
        }

        var defaultLocal = Path.Combine(workingDirectory, "wikimaths.json");
        if (File.Exists(defaultLocal))
        {
            return ConfigLoader.LoadFromFile(defaultLocal);
        }

        var defaultExeDir = Path.Combine(AppContext.BaseDirectory, "wikimaths.json");
        if (File.Exists(defaultExeDir))
        {
            return ConfigLoader.LoadFromFile(defaultExeDir);
        }

        return new WikiMathsConfig();
    }

    private static string? ResolvePassword(CliArguments cli, string? username)
    {
        if (!string.IsNullOrEmpty(cli.Password))
        {
            return cli.Password;
        }

        if (cli.ReadPasswordFromStdin)
        {
            return Console.In.ReadLine();
        }

        var fromEnv = Environment.GetEnvironmentVariable(PasswordEnvironmentVariable);
        if (!string.IsNullOrEmpty(fromEnv))
        {
            return fromEnv;
        }

        if (!string.IsNullOrWhiteSpace(username) && !Console.IsInputRedirected)
        {
            Console.Write($"Wikipedia password for '{username}' (leave blank for anonymous): ");
            return ReadMaskedPassword();
        }

        return null;
    }

    private static string ReadMaskedPassword()
    {
        var sb = new StringBuilder();
        while (true)
        {
            var key = Console.ReadKey(intercept: true);
            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }

            if (key.Key == ConsoleKey.Backspace && sb.Length > 0)
            {
                sb.Length--;
                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                sb.Append(key.KeyChar);
            }
        }

        return sb.ToString();
    }
}
