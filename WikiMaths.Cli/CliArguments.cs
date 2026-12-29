using WikiMaths.Models;

namespace WikiMaths.Cli;

public sealed class CliArguments
{
    public string? ConfigPath { get; init; }
    public string? Username { get; init; }
    public string? Password { get; init; }
    public bool ReadPasswordFromStdin { get; init; }
    public string? Database1Path { get; init; }
    public string? Database2Path { get; init; }
    public IReadOnlyList<SeedPageFragment> Seeds { get; init; } = [];
    public int? MaxTerms { get; init; }
    public int MaxDepth { get; init; } = 6;
    public int? RateLimitMs { get; init; }
    public string? LogLevel { get; init; }
    public string? LogPath { get; init; }
    public bool UseStdout { get; init; }
    public bool ResetBookmark { get; init; }
    public bool ShowHelp { get; init; }

    public static CliArguments Parse(string[] args)
    {
        string? configPath = null;
        string? username = null;
        string? password = null;
        var readPasswordFromStdin = false;
        string? db1 = null;
        string? db2 = null;
        var seeds = new List<SeedPageFragment>();
        int? maxTerms = null;
        var maxDepth = 6;
        int? rateLimitMs = null;
        string? logLevel = null;
        string? logPath = null;
        var useStdout = false;
        var resetBookmark = false;
        var showHelp = false;

        string RequireValue(string flag, int index)
        {
            if (index + 1 >= args.Length)
            {
                throw new ArgumentException($"Missing value for option '{flag}'.");
            }

            return args[index + 1];
        }

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            switch (arg)
            {
                case "-h":
                case "--help":
                    showHelp = true;
                    break;
                case "-c":
                case "--config":
                    configPath = RequireValue(arg, i++);
                    break;
                case "-u":
                case "--username":
                    username = RequireValue(arg, i++);
                    break;
                case "-p":
                case "--password":
                    password = RequireValue(arg, i++);
                    break;
                case "--password-stdin":
                    readPasswordFromStdin = true;
                    break;
                case "--db1":
                    db1 = RequireValue(arg, i++);
                    break;
                case "--db2":
                    db2 = RequireValue(arg, i++);
                    break;
                case "--seed":
                    seeds.Add(SeedPageFragment.Parse(RequireValue(arg, i++), SeedKind.AreaList));
                    break;
                case "--seed-term":
                    seeds.Add(SeedPageFragment.Parse(RequireValue(arg, i++), SeedKind.Term));
                    break;
                case "--max-terms":
                {
                    var raw = RequireValue(arg, i++);
                    if (!int.TryParse(raw, out var val) || val <= 0)
                    {
                        throw new ArgumentException($"Invalid positive integer for '{arg}': '{raw}'.");
                    }

                    maxTerms = val;
                    break;
                }
                case "--max-depth":
                {
                    var raw = RequireValue(arg, i++);
                    if (!int.TryParse(raw, out var val) || val < 0)
                    {
                        throw new ArgumentException($"Invalid non-negative integer for '{arg}': '{raw}'.");
                    }

                    maxDepth = val;
                    break;
                }
                case "--rate-limit-ms":
                {
                    var raw = RequireValue(arg, i++);
                    if (!int.TryParse(raw, out var val) || val < 0)
                    {
                        throw new ArgumentException($"Invalid non-negative integer for '{arg}': '{raw}'.");
                    }

                    rateLimitMs = val;
                    break;
                }
                case "--log-level":
                    logLevel = RequireValue(arg, i++);
                    break;
                case "--log-path":
                    logPath = RequireValue(arg, i++);
                    break;
                case "--stdout":
                    useStdout = true;
                    break;
                case "--reset-bookmark":
                    resetBookmark = true;
                    break;
                default:
                    throw new ArgumentException($"Unknown CLI option '{arg}'. Use --help for usage.");
            }
        }

        return new CliArguments
        {
            ConfigPath = configPath,
            Username = username,
            Password = password,
            ReadPasswordFromStdin = readPasswordFromStdin,
            Database1Path = db1,
            Database2Path = db2,
            Seeds = seeds,
            MaxTerms = maxTerms,
            MaxDepth = maxDepth,
            RateLimitMs = rateLimitMs,
            LogLevel = logLevel,
            LogPath = logPath,
            UseStdout = useStdout,
            ResetBookmark = resetBookmark,
            ShowHelp = showHelp
        };
    }

    public static string UsageText => """
        WikiMaths - Build a local SQLite dictionary of Wikipedia mathematical definitions & terms

        Usage:
          WikiMaths [options]

        Options:
          -c, --config <path>       Path to JSON config file (default: wikimaths.json if present; plaintext passwords rejected)
          -u, --username <user>     Wikipedia username (optional; can also be set in config)
          -p, --password <pass>     Wikipedia password / BotPassword (CLI only, never in config)
              --password-stdin      Read Wikipedia password from stdin (env WIKIMATHS_WIKIPEDIA_PASSWORD also supported)
              --db1 <path>          Primary SQLite DB directory or .db file (default: {Pwd}/data)
              --db2 <path>          Secondary SQLite DB directory or .db file (default: {Pwd}/data2)
              --seed <Page#Anchor>  Area seed page fragment (repeatable; default: Mathematics#Areas_of_mathematics)
              --seed-term <Page>    Direct mathematical term seed page (repeatable)
              --max-terms <n>       Stop after scraping at most <n> terms in this run
              --max-depth <n>       Maximum recursive term traversal depth (default: 6)
              --rate-limit-ms <ms>  Minimum milliseconds between Wikipedia API calls (default: 1000)
              --log-level <level>   Serilog default level (default: Warning)
              --log-path <path>     Rolling log file path pattern (default: logs/wikimaths-.log)
              --stdout              Output line-by-line progress to stdout instead of the 5-line console UI
              --reset-bookmark      Clear existing crawl bookmark and start from seeds
          -h, --help                Show this help message
        """;
}
