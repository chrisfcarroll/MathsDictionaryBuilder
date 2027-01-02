namespace WikiMaths.Models;

public abstract record MathsTerm(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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

    /// <summary>All extracted definitions for this term, each classified by <see cref="DefinitionKind"/>.</summary>
    public IReadOnlyList<MathsDefinition> Definitions { get; init; } = [];

    /// <summary>Linked Wikidata QID (e.g. <c>Q83478</c>) captured from Wikipedia page properties.</summary>
    public string? WikidataQid { get; init; }

    /// <summary>Primary definition text: formal definition when present, otherwise informal definition.</summary>
    public string TextDefinition => !string.IsNullOrWhiteSpace(FormalDefinition)
        ? FormalDefinition
        : InformalDefinition;

    /// <summary>Primary Markdown definition: formal Markdown when present, otherwise informal Markdown.</summary>
    public string MarkdownDefinition => !string.IsNullOrWhiteSpace(MarkdownFormalDefinition)
        ? MarkdownFormalDefinition
        : MarkdownInformalDefinition;

    public bool IsInformalOnly => DefinitionForm == DefinitionForm.InformalOnly;

    public static MathsTerm Create(
        TermKind kind,
        string pageTitle,
        string displayName,
        string wikipediaUrl,
        string informalDefinition,
        string markdownInformalDefinition,
        string formalDefinition,
        string markdownFormalDefinition,
        DefinitionForm definitionForm,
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
        string classificationSource = "Heuristic",
        IReadOnlyList<MathsDefinition>? definitions = null,
        string? wikidataQid = null)
    {
        var defs = definitions ?? [];
        return kind switch
        {
            TermKind.InformalObject => new InformalMathsObject(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            TermKind.DefinedObject => new DefinedMathsObject(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            TermKind.AxiomatisedStructure => new AxiomatisedStructure(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            TermKind.Operation => new MathsOperation(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            TermKind.Property => new MathsProperty(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            TermKind.Relationship => new MathsRelationship(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            TermKind.Theorem => new MathsTheorem(
                pageTitle, displayName, wikipediaUrl,
                informalDefinition, markdownInformalDefinition, formalDefinition, markdownFormalDefinition, definitionForm,
                axioms, markdownAxioms, operations, markdownOperations,
                glossOrLeadSection, isGlossFallbackToLead, tableOfContentsMarkdown,
                referencedTermTitles, areas, scrapedAtUtc, classificationConfidence, classificationSource) { Definitions = defs, WikidataQid = wikidataQid },
            _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unsupported term kind.")
        };
    }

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

/// <summary>Umbrella or primitive mathematical object with an informal definition only (e.g. Number, Quantity, Shape).</summary>
public sealed record InformalMathsObject(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.InformalObject;
}

/// <summary>Mathematical object defined formally/constructively in terms of simpler objects (e.g. Prime number, Rational number, Scheme).</summary>
public sealed record DefinedMathsObject(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.DefinedObject;
}

/// <summary>Axiomatised mathematical structure or number/axiom system (e.g. Set, Natural number, Integer, Rational, Real, Group, Vector space, Peano axioms, ZFC).</summary>
public sealed record AxiomatisedStructure(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.AxiomatisedStructure;
}

/// <summary>Operations, functions, maps, operators, transforms, and algorithms acting on mathematical objects.</summary>
public sealed record MathsOperation(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Operation;
}

/// <summary>Mathematical adjectives / unary predicates (e.g. open, closed, analytic, continuous, compact, associative).</summary>
public sealed record MathsProperty(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Property;
}

/// <summary>Relations / n-ary predicates mapping objects to truth values (e.g. equality, orderings, equivalence, isomorphism).</summary>
public sealed record MathsRelationship(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Relationship;
}

/// <summary>Named statements about mathematical terms: theorems, lemmas, corollaries, conjectures, laws, identities, and named proofs.</summary>
public sealed record MathsTheorem(
    string PageTitle,
    string DisplayName,
    string WikipediaUrl,
    string InformalDefinition,
    string MarkdownInformalDefinition,
    string FormalDefinition,
    string MarkdownFormalDefinition,
    DefinitionForm DefinitionForm,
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
    : MathsTerm(
        PageTitle, DisplayName, WikipediaUrl,
        InformalDefinition, MarkdownInformalDefinition, FormalDefinition, MarkdownFormalDefinition, DefinitionForm,
        Axioms, MarkdownAxioms, Operations, MarkdownOperations,
        GlossOrLeadSection, IsGlossFallbackToLead, TableOfContentsMarkdown,
        ReferencedTermTitles, Areas, ScrapedAtUtc, ClassificationConfidence, ClassificationSource)
{
    public override TermKind Kind => TermKind.Theorem;
}
