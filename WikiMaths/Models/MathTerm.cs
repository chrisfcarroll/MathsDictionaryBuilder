namespace WikiMaths.Models;

public abstract record MathTerm(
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
    DateTimeOffset ScrapedAtUtc,
    double ClassificationConfidence = 1.0,
    string ClassificationSource = "Heuristic")
{
    public abstract TermKind Kind { get; }

    public static MathTerm Create(
        TermKind kind,
        string pageTitle,
        string displayName,
        string wikipediaUrl,
        string textDefinition,
        string markdownDefinition,
        IReadOnlyList<string> axioms,
        IReadOnlyList<string> markdownAxioms,
        IReadOnlyList<string> operations,
        IReadOnlyList<string> markdownOperations,
        string glossOrLeadSection,
        bool isGlossFallbackToLead,
        string tableOfContentsMarkdown,
        IReadOnlyList<string> referencedTermTitles,
        IReadOnlyList<string> areas,
        DateTimeOffset scrapedAtUtc,
        double classificationConfidence = 1.0,
        string classificationSource = "Heuristic") => kind switch
        {
            TermKind.Object => new MathObject(
                pageTitle, displayName, wikipediaUrl, textDefinition, markdownDefinition,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource),
            TermKind.Operation => new MathOperation(
                pageTitle, displayName, wikipediaUrl, textDefinition, markdownDefinition,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource),
            TermKind.Property => new MathProperty(
                pageTitle, displayName, wikipediaUrl, textDefinition, markdownDefinition,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource),
            TermKind.Relationship => new MathRelationship(
                pageTitle, displayName, wikipediaUrl, textDefinition, markdownDefinition,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource),
            TermKind.Theorem => new MathTheorem(
                pageTitle, displayName, wikipediaUrl, textDefinition, markdownDefinition,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource),
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported term kind.")
        };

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

/// <summary>Mathematical nouns: sets, numbers, rings, fields, spaces, structures.</summary>
public sealed record MathObject(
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
    DateTimeOffset ScrapedAtUtc,
    double ClassificationConfidence = 1.0,
    string ClassificationSource = "Heuristic")
    : MathTerm(
        PageTitle, DisplayName, WikipediaUrl, TextDefinition, MarkdownDefinition,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Object;
}

/// <summary>Operations, functions, maps, operators, transforms, and algorithms acting on mathematical objects.</summary>
public sealed record MathOperation(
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
    DateTimeOffset ScrapedAtUtc,
    double ClassificationConfidence = 1.0,
    string ClassificationSource = "Heuristic")
    : MathTerm(
        PageTitle, DisplayName, WikipediaUrl, TextDefinition, MarkdownDefinition,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Operation;
}

/// <summary>Mathematical adjectives / unary predicates: open, closed, analytic, continuous, compact.</summary>
public sealed record MathProperty(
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
    DateTimeOffset ScrapedAtUtc,
    double ClassificationConfidence = 1.0,
    string ClassificationSource = "Heuristic")
    : MathTerm(
        PageTitle, DisplayName, WikipediaUrl, TextDefinition, MarkdownDefinition,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Property;
}

/// <summary>Relations / n-ary predicates mapping objects to truth values: equality, orderings, congruence, isomorphism.</summary>
public sealed record MathRelationship(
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
    DateTimeOffset ScrapedAtUtc,
    double ClassificationConfidence = 1.0,
    string ClassificationSource = "Heuristic")
    : MathTerm(
        PageTitle, DisplayName, WikipediaUrl, TextDefinition, MarkdownDefinition,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Relationship;
}

/// <summary>Statements about mathematical terms: theorems, lemmas, corollaries, conjectures, laws, identities, and named proofs.</summary>
public sealed record MathTheorem(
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
    DateTimeOffset ScrapedAtUtc,
    double ClassificationConfidence = 1.0,
    string ClassificationSource = "Heuristic")
    : MathTerm(
        PageTitle, DisplayName, WikipediaUrl, TextDefinition, MarkdownDefinition,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Theorem;
}
