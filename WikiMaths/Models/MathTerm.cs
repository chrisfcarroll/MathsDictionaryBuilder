namespace WikiMaths.Models;

public sealed record MathTerm(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string TextDefinition,
    string MarkdownDefinition,
    IReadOnlyList<string> Axioms,
    IReadOnlyList<string> MarkdownAxioms,
    IReadOnlyList<string> Operations,
    IReadOnlyList<string> MarkdownOperations,
    string GlossOrLeadSection,
    bool IsGlossFallbackToLead,
    string TableOfContentsMarkdown,
    IReadOnlyList<string> ReferencedTermTitles,
    IReadOnlyList<string> Areas,
    DateTimeOffset ScrapedAtUtc)
{
    public static string NormalizeKey(string pageTitle)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pageTitle);
        return Uri.UnescapeDataString(pageTitle.Trim())
            .Replace('_', ' ')
            .Trim();
    }

    public static string BuildWikipediaUrl(string pageTitle)
    {
        var normalized = NormalizeKey(pageTitle).Replace(' ', '_');
        return $"https://en.wikipedia.org/wiki/{Uri.EscapeDataString(normalized).Replace("%2F", "/").Replace("%28", "(").Replace("%29", ")").Replace("%3A", ":")}";
    }
}
