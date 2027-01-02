namespace WikiMaths.Models;

public sealed record WikipediaSection(
    int Index,
    int TocLevel,
    int HeadingLevel,
    string Number,
    string Line,
    string Anchor);

public sealed record WikipediaPageContent(
    int PageId,
    string Title,
    string DisplayTitle,
    string CanonicalUrl,
    string HtmlContent,
    IReadOnlyList<WikipediaSection> Sections,
    IReadOnlyList<string> Categories,
    IReadOnlyList<string> InternalLinks,
    string? WikidataQid = null,
    string? ShortDescription = null,
    WikidataEntityOntology? WikidataOntology = null);

/// <summary>
/// Supplied via CLI input or environment; <see cref="ToString"/> redacts <see cref="Password"/>.
/// </summary>
public sealed record WikipediaCredentials(string? Username, string? Password)
{
    public bool HasCredentials =>
        !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrEmpty(Password);

    public override string ToString() =>
        string.IsNullOrWhiteSpace(Username)
            ? "WikipediaCredentials(Anonymous)"
            : $"WikipediaCredentials(Username={Username}, Password=***)";
}
