namespace WikiMaths.Models;

public sealed record MathArea(
    string Name,
    string SourcePageTitle,
    string SectionAnchor,
    string? MainArticleTitle,
    string WikipediaUrl,
    string TopLevelDescription,
    IReadOnlyList<string> BaseTerms,
    DateTimeOffset ScrapedAtUtc)
{
    public string Key => $"{MathTerm.NormalizeKey(SourcePageTitle)}#{SectionAnchor}";
}
