using System.Text.Json.Serialization;
using WikiMaths.Models;

namespace WikiMaths.ExternalRequiredAdapters.Wikipedia;

public sealed class MediaWikiError
{
    [JsonPropertyName("code")]
    public string? Code { get; set; }

    [JsonPropertyName("info")]
    public string? Info { get; set; }
}

public sealed class ParseApiResponse
{
    [JsonPropertyName("error")]
    public MediaWikiError? Error { get; set; }

    [JsonPropertyName("parse")]
    public ParsePayload? Parse { get; set; }
}

public sealed class ParsePayload
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = string.Empty;

    [JsonPropertyName("pageid")]
    public int PageId { get; set; }

    [JsonPropertyName("displaytitle")]
    public string? DisplayTitle { get; set; }

    [JsonPropertyName("text")]
    public string? Text { get; set; }

    [JsonPropertyName("sections")]
    public List<ParseSectionDto>? Sections { get; set; }

    [JsonPropertyName("categories")]
    public List<ParseCategoryDto>? Categories { get; set; }

    [JsonPropertyName("links")]
    public List<ParseLinkDto>? Links { get; set; }

    [JsonPropertyName("properties")]
    public Dictionary<string, System.Text.Json.JsonElement>? Properties { get; set; }
}

public sealed class ParseSectionDto
{
    [JsonPropertyName("toclevel")]
    public int TocLevel { get; set; }

    [JsonPropertyName("level")]
    public string? Level { get; set; }

    [JsonPropertyName("line")]
    public string? Line { get; set; }

    [JsonPropertyName("number")]
    public string? Number { get; set; }

    [JsonPropertyName("index")]
    public string? Index { get; set; }

    [JsonPropertyName("anchor")]
    public string? Anchor { get; set; }
}

public sealed class ParseCategoryDto
{
    [JsonPropertyName("category")]
    public string? Category { get; set; }

    [JsonPropertyName("hidden")]
    public bool Hidden { get; set; }
}

public sealed class ParseLinkDto
{
    [JsonPropertyName("ns")]
    public int Namespace { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    [JsonPropertyName("exists")]
    public bool Exists { get; set; }
}

public sealed class LoginTokenResponse
{
    [JsonPropertyName("error")]
    public MediaWikiError? Error { get; set; }

    [JsonPropertyName("query")]
    public LoginTokenQuery? Query { get; set; }
}

public sealed class LoginTokenQuery
{
    [JsonPropertyName("tokens")]
    public LoginTokensPayload? Tokens { get; set; }
}

public sealed class LoginTokensPayload
{
    [JsonPropertyName("logintoken")]
    public string? LoginToken { get; set; }
}

public sealed class LoginActionResponse
{
    [JsonPropertyName("error")]
    public MediaWikiError? Error { get; set; }

    [JsonPropertyName("login")]
    public LoginResultPayload? Login { get; set; }
}

public sealed class LoginResultPayload
{
    [JsonPropertyName("result")]
    public string? Result { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }

    [JsonPropertyName("lgusername")]
    public string? Username { get; set; }
}

public sealed class ChatCompletionRequest
{
    [JsonPropertyName("model")]
    public string Model { get; set; } = string.Empty;

    [JsonPropertyName("temperature")]
    public double Temperature { get; set; }

    [JsonPropertyName("messages")]
    public List<ChatMessageDto> Messages { get; set; } = [];
}

public sealed class ChatMessageDto
{
    [JsonPropertyName("role")]
    public string Role { get; set; } = string.Empty;

    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;
}

public sealed class ChatCompletionResponse
{
    [JsonPropertyName("choices")]
    public List<ChatChoiceDto>? Choices { get; set; }
}

public sealed class ChatChoiceDto
{
    [JsonPropertyName("message")]
    public ChatMessageDto? Message { get; set; }
}

public sealed class LlmClassificationResult
{
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("confidence")]
    public double Confidence { get; set; }

    [JsonPropertyName("reason")]
    public string? Reason { get; set; }
}

public sealed class LlmBlockSelectionResult
{
    [JsonPropertyName("informal_block_ids")]
    public List<int>? InformalBlockIds { get; set; }

    [JsonPropertyName("formal_block_ids")]
    public List<int>? FormalBlockIds { get; set; }

    [JsonPropertyName("axiom_block_ids")]
    public List<int>? AxiomBlockIds { get; set; }

    [JsonPropertyName("operation_block_ids")]
    public List<int>? OperationBlockIds { get; set; }
}

public sealed class LlmLinkFilterResult
{
    [JsonPropertyName("related_maths_titles")]
    public List<string>? RelatedMathsTitles { get; set; }
}

public sealed class CrawlBookmarkDto
{
    public string RunId { get; set; } = string.Empty;
    public bool IsInitialized { get; set; }
    public List<SeedFragmentDto> PendingSeeds { get; set; } = [];
    public List<TermWorkItemDto> PendingTerms { get; set; } = [];
    public List<string> CompletedAreas { get; set; } = [];
    public List<string> CompletedAreaPages { get; set; } = [];
    public List<string> CompletedTerms { get; set; } = [];
    public List<string> CompletedAliases { get; set; } = [];
    public List<string> CompletedPeople { get; set; } = [];
    public List<string> CompletedPublications { get; set; } = [];
    public List<string> CompletedOtherTopics { get; set; } = [];
    public List<string> SkippedNonMathsPages { get; set; } = [];
    public string? CurrentItem { get; set; }
    public string? LastSavedTitle { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }

    public static CrawlBookmarkDto FromDomain(CrawlBookmark b) => new()
    {
        RunId = b.RunId,
        IsInitialized = b.IsInitialized,
        PendingSeeds = b.PendingSeeds
            .Select(s => new SeedFragmentDto { PageTitle = s.PageTitle, SectionAnchor = s.SectionAnchor, Kind = (int)s.Kind })
            .ToList(),
        PendingTerms = b.PendingTerms
            .Select(t => new TermWorkItemDto { PageTitle = t.PageTitle, SourceArea = t.SourceArea, Depth = t.Depth })
            .ToList(),
        CompletedAreas = [.. b.CompletedAreas],
        CompletedAreaPages = [.. b.CompletedAreaPages],
        CompletedTerms = [.. b.CompletedTerms],
        CompletedAliases = [.. b.CompletedAliases],
        CompletedPeople = [.. b.CompletedPeople],
        CompletedPublications = [.. b.CompletedPublications],
        CompletedOtherTopics = [.. b.CompletedOtherTopics],
        SkippedNonMathsPages = [.. b.SkippedNonMathsPages],
        CurrentItem = b.CurrentItem,
        LastSavedTitle = b.LastSavedTitle,
        UpdatedAtUtc = b.UpdatedAtUtc
    };

    public CrawlBookmark ToDomain() => new()
    {
        RunId = RunId,
        IsInitialized = IsInitialized,
        PendingSeeds = PendingSeeds
            .Select(s => new SeedPageFragment(s.PageTitle, s.SectionAnchor, (SeedKind)s.Kind))
            .ToList(),
        PendingTerms = PendingTerms
            .Select(t => new TermWorkItem(t.PageTitle, t.SourceArea, t.Depth))
            .ToList(),
        CompletedAreas = new HashSet<string>(CompletedAreas, StringComparer.OrdinalIgnoreCase),
        CompletedAreaPages = new HashSet<string>(CompletedAreaPages, StringComparer.OrdinalIgnoreCase),
        CompletedTerms = new HashSet<string>(CompletedTerms, StringComparer.OrdinalIgnoreCase),
        CompletedAliases = new HashSet<string>(CompletedAliases, StringComparer.OrdinalIgnoreCase),
        CompletedPeople = new HashSet<string>(CompletedPeople, StringComparer.OrdinalIgnoreCase),
        CompletedPublications = new HashSet<string>(CompletedPublications, StringComparer.OrdinalIgnoreCase),
        CompletedOtherTopics = new HashSet<string>(CompletedOtherTopics, StringComparer.OrdinalIgnoreCase),
        SkippedNonMathsPages = new HashSet<string>(SkippedNonMathsPages, StringComparer.OrdinalIgnoreCase),
        CurrentItem = CurrentItem,
        LastSavedTitle = LastSavedTitle,
        UpdatedAtUtc = UpdatedAtUtc
    };
}

public sealed class SeedFragmentDto
{
    public string PageTitle { get; set; } = string.Empty;
    public string? SectionAnchor { get; set; }
    public int Kind { get; set; }
}

public sealed class TermWorkItemDto
{
    public string PageTitle { get; set; } = string.Empty;
    public string? SourceArea { get; set; }
    public int Depth { get; set; }
}

[JsonSourceGenerationOptions(PropertyNameCaseInsensitive = true, WriteIndented = false)]
[JsonSerializable(typeof(ParseApiResponse))]
[JsonSerializable(typeof(LoginTokenResponse))]
[JsonSerializable(typeof(LoginActionResponse))]
[JsonSerializable(typeof(ChatCompletionRequest))]
[JsonSerializable(typeof(ChatCompletionResponse))]
[JsonSerializable(typeof(LlmClassificationResult))]
[JsonSerializable(typeof(LlmBlockSelectionResult))]
[JsonSerializable(typeof(LlmLinkFilterResult))]
[JsonSerializable(typeof(CrawlBookmarkDto))]
[JsonSerializable(typeof(List<string>))]
[JsonSerializable(typeof(WikiMathsConfig))]
public partial class AdapterJsonContext : JsonSerializerContext
{
}
