namespace WikiMaths.Models;

public sealed record MathsPerson(
    string PageTitle,
    string Name,
    string WikipediaUrl,
    string Summary,
    IReadOnlyList<string> RelatedDomainTitles,
    DateTimeOffset ScrapedAtUtc);

public sealed record MathsPublication(
    string PageTitle,
    string Title,
    string WikipediaUrl,
    string Summary,
    IReadOnlyList<string> RelatedDomainTitles,
    DateTimeOffset ScrapedAtUtc);

public sealed record OtherMathsTopic(
    string PageTitle,
    string Title,
    string WikipediaUrl,
    string Summary,
    IReadOnlyList<string> ReferencedTitles,
    DateTimeOffset ScrapedAtUtc);

public sealed record IrrelevantPage(
    string PageTitle,
    string WikipediaUrl,
    string Reason,
    double Confidence,
    DateTimeOffset RecordedAtUtc);
