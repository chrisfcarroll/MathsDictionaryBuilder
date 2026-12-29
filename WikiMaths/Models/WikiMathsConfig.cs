namespace WikiMaths.Models;

public sealed class WikiMathsConfig
{
    public WikipediaConfig Wikipedia { get; set; } = new();
    public StorageConfig Storage { get; set; } = new();
    public List<SeedConfig> Seeds { get; set; } =
    [
        new SeedConfig
        {
            PageTitle = "Mathematics",
            SectionAnchor = "Areas_of_mathematics",
            Kind = "AreaList"
        }
    ];
    public LoggingConfig Logging { get; set; } = new();
}

public sealed class WikipediaConfig
{
    public string BaseUrl { get; set; } = "https://en.wikipedia.org/w/api.php";
    public string? Username { get; set; }
    public string UserAgent { get; set; } =
        "WikiMaths/1.0 (+https://github.com/local/WikiMaths; registered low-use mathematical dictionary builder)";
    public int MinRequestIntervalMs { get; set; } = 1000;
    public int MaxConcurrentRequests { get; set; } = 1;
}

public sealed class StorageConfig
{
    public string Database1Directory { get; set; } = "data";
    public string Database2Directory { get; set; } = "data2";
    public string DatabaseFileName { get; set; } = "wikimaths.db";
}

public sealed class SeedConfig
{
    public string PageTitle { get; set; } = "Mathematics";
    public string? SectionAnchor { get; set; } = "Areas_of_mathematics";
    public string Kind { get; set; } = "AreaList";

    public SeedPageFragment ToDomain()
    {
        var kind = Enum.TryParse<SeedKind>(Kind, ignoreCase: true, out var parsed)
            ? parsed
            : SeedKind.AreaList;
        return new SeedPageFragment(MathTerm.NormalizeKey(PageTitle), SectionAnchor, kind);
    }
}

public sealed class LoggingConfig
{
    public string DefaultLevel { get; set; } = "Warning";
    public string LogFilePath { get; set; } = "logs/wikimaths-.log";
    public int RetainedFileCountLimit { get; set; } = 14;
}
