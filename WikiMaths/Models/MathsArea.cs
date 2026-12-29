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
    /// <summary>
    /// Canonical key coalescing a seed subheading (e.g. Mathematics#Number_theory) with its dedicated main article (Number theory).
    /// </summary>
    public string Key => MathsTerm.NormalizeKey(!string.IsNullOrWhiteSpace(MainArticleTitle) ? MainArticleTitle : Name);
}
