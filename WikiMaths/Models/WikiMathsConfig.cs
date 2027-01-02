namespace WikiMaths.Models;

public sealed class WikiMathsConfig
{
    public WikipediaConfig Wikipedia { get; set; } = new();
    public StorageConfig Storage { get; set; } = new();
    public ClassifierConfig Classifier { get; set; } = new();
    public ExtractorConfig Extractor { get; set; } = new();
    public CrawlConfig Crawl { get; set; } = new();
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

public sealed class ExtractorConfig
{
    /// <summary>One of: "Deterministic", "LocalLlm".</summary>
    public string Provider { get; set; } = "Deterministic";
    public bool FallbackToDeterministicOnFailure { get; set; } = true;
    public string LocalLlmEndpoint { get; set; } = "http://localhost:11434/v1/chat/completions";
    public string LocalLlmModel { get; set; } = "qwen2.5:7b";
    public int LocalLlmTimeoutSeconds { get; set; } = 45;
    public int MaxBlocksPerPage { get; set; } = 40;
    public int MaxCharsPerBlockPreview { get; set; } = 320;
}

public sealed class ClassifierConfig
{
    /// <summary>One of: "Heuristic", "OnnxGliClass", "LocalLlm".</summary>
    public string Provider { get; set; } = "Heuristic";
    public bool FallbackToHeuristicOnFailure { get; set; } = true;
    public double MinConfidenceThreshold { get; set; } = 0.35;

    // OnnxGliClass settings
    public string OnnxModelPath { get; set; } = "models/gliclass-modern-base-v2.0-init/model-int8-quantized.onnx";
    public string OnnxTokenizerPath { get; set; } = "models/gliclass-modern-base-v2.0-init/tokenizer.json";
    public string HuggingFaceRepo { get; set; } = "knowledgator/gliclass-modern-base-v2.0-init";
    public string HuggingFaceModelFile { get; set; } = "onnx/model-int8-quantized.onnx";
    public bool OnnxPromptFirst { get; set; } = true;
    public bool AutoDownloadOnnxModel { get; set; } = false;
    public int MaxInputTokens { get; set; } = 512;

    // LocalLlm (Ollama / llama-server / OpenAI-compatible) settings
    public string LocalLlmEndpoint { get; set; } = "http://localhost:11434/v1/chat/completions";
    public string LocalLlmModel { get; set; } = "qwen2.5:7b";
    public int LocalLlmTimeoutSeconds { get; set; } = 30;
}

public sealed class CrawlConfig
{
    public bool RecurseIntoOtherTopics { get; set; } = false;
    public bool RecurseIntoPeople { get; set; } = false;
    public bool RecurseIntoPublications { get; set; } = false;
}

public sealed class WikipediaConfig
{
    public string BaseUrl { get; set; } = "https://en.wikipedia.org/w/api.php";
    public string WikidataApiBaseUrl { get; set; } = "https://www.wikidata.org/w/api.php";
    public bool EnableWikidataOntology { get; set; } = true;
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
        return new SeedPageFragment(MathsTerm.NormalizeKey(PageTitle), SectionAnchor, kind);
    }
}

public sealed class LoggingConfig
{
    public string DefaultLevel { get; set; } = "Warning";
    public string LogFilePath { get; set; } = "logs/wikimaths-.log";
    public int RetainedFileCountLimit { get; set; } = 14;
}
