namespace WikiMaths.Models;

public sealed record TermWorkItem(string PageTitle, string? SourceArea, int Depth);

public sealed class CrawlBookmark
{
    public string RunId { get; set; } = Guid.NewGuid().ToString("N");
    public bool IsInitialized { get; set; }
    public List<SeedPageFragment> PendingSeeds { get; set; } = [];
    public List<TermWorkItem> PendingTerms { get; set; } = [];
    public HashSet<string> CompletedAreas { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CompletedAreaPages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CompletedTerms { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CompletedAliases { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CompletedPeople { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CompletedPublications { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> CompletedOtherTopics { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public HashSet<string> SkippedNonMathsPages { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string? CurrentItem { get; set; }
    public string? LastSavedTitle { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;

    public bool IsAlreadyProcessed(string normalizedTitle) =>
        CompletedTerms.Contains(normalizedTitle) ||
        CompletedAliases.Contains(normalizedTitle) ||
        CompletedAreaPages.Contains(normalizedTitle) ||
        CompletedPeople.Contains(normalizedTitle) ||
        CompletedPublications.Contains(normalizedTitle) ||
        CompletedOtherTopics.Contains(normalizedTitle) ||
        SkippedNonMathsPages.Contains(normalizedTitle);

    public CrawlBookmark Clone() => new()
    {
        RunId = RunId,
        IsInitialized = IsInitialized,
        PendingSeeds = [.. PendingSeeds],
        PendingTerms = [.. PendingTerms],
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
