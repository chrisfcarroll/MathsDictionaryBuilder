namespace WikiMaths.Models;

public sealed record MathsArea(
    string Name,
    string SourcePageTitle,
    string SectionAnchor,
    string? MainArticleTitle,
    string WikipediaUrl,
    string TopLevelDescription,
    IReadOnlyList<string> BaseTerms,
    DateTimeOffset ScrapedAtUtc)
{
    public string Key => $"{MathsTerm.NormalizeKey(SourcePageTitle)}#{SectionAnchor}";
}
