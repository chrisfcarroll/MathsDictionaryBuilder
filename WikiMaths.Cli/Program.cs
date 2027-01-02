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
