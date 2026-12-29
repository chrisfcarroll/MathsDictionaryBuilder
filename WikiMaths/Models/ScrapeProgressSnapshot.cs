namespace WikiMaths.Models;

public sealed record ScrapeProgressSnapshot(
    string Status,
    int AreasCovered,
    int QueuedAreas,
    int TermsCovered,
    int QueuedTerms,
    IReadOnlyList<string> CurrentlyScrapingTerms,
    string? LastSavedTitle,
    TimeSpan Elapsed,
    int PeopleCovered = 0,
    int PublicationsCovered = 0,
    int OtherTopicsCovered = 0,
    int IrrelevanciesSkipped = 0);

public sealed record DictionaryBuildSummary(
    int AreasCovered,
    int TermsCovered,
    int PendingTermsRemaining,
    int SkippedNonMathsCount,
    bool WasResumed,
    bool WasCancelled,
    TimeSpan Elapsed,
    int PeopleCovered = 0,
    int PublicationsCovered = 0,
    int OtherTopicsCovered = 0);

public sealed record DictionaryBuildOptions(
    IReadOnlyList<SeedPageFragment> Seeds,
    WikipediaCredentials Credentials,
    int? MaxTerms = null,
    int MaxDepth = 6,
    bool ResetBookmark = false,
    bool RecurseIntoOtherTopics = false,
    bool RecurseIntoPeople = false,
    bool RecurseIntoPublications = false);
