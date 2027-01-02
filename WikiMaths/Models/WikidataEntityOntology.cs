namespace WikiMaths.Models;

/// <summary>
/// Verified Wikidata QIDs used for deterministic ontological classification and entity-link filtering.
/// </summary>
public static class WikidataQids
{
    public const string Human = "Q5";
    public const string Mathematician = "Q170790";
    public const string Logician = "Q14565331";
    public const string Statistician = "Q2732142";

    public const string BranchOfMathematics = "Q1936384";
    public const string Theorem = "Q65943";
    public const string Conjecture = "Q319141";
    public const string AxiomaticSystem = "Q792542";
    public const string AlgebraicStructure = "Q205464";
    public const string MathematicalOperation = "Q3884033";
    public const string MathematicalProperty = "Q3924032";
    public const string BinaryRelation = "Q130901";

    public const string WrittenWork = "Q47461344";
    public const string LiteraryWork = "Q7725634";
    public const string Book = "Q571";
    public const string AcademicJournal = "Q737498";
    public const string ReferenceWork = "Q13136";
    public const string AcademicWork = "Q10383930";

    public const string Software = "Q7397";

    public const string City = "Q515";
    public const string BigCity = "Q1549591";
    public const string Country = "Q6256";
    public const string HumanSettlement = "Q486972";
    public const string Asteroid = "Q3863";
    public const string Crater = "Q3240715";
    public const string University = "Q3918";
    public const string Organization = "Q43229";
    public const string Award = "Q618779";
}

/// <summary>
/// Lightweight CC0 Wikidata ontology snapshot (<c>P31</c> instance-of, <c>P279</c> subclass-of, <c>P106</c> occupation).
/// </summary>
public sealed record WikidataEntityOntology(
    string Qid,
    IReadOnlyList<string> InstanceOfQids,
    IReadOnlyList<string> SubclassOfQids,
    IReadOnlyList<string> OccupationQids)
{
    public bool HasInstanceOf(string qid) =>
        InstanceOfQids.Contains(qid, StringComparer.OrdinalIgnoreCase);

    public bool HasSubclassOf(string qid) =>
        SubclassOfQids.Contains(qid, StringComparer.OrdinalIgnoreCase);

    public bool HasOccupation(string qid) =>
        OccupationQids.Contains(qid, StringComparer.OrdinalIgnoreCase);

    public bool IsHuman => HasInstanceOf(WikidataQids.Human);

    public bool HasMathematicalOccupation =>
        HasOccupation(WikidataQids.Mathematician) ||
        HasOccupation(WikidataQids.Logician) ||
        HasOccupation(WikidataQids.Statistician);

    public bool IsGeographicOrAstronomical =>
        HasInstanceOf(WikidataQids.City) ||
        HasInstanceOf(WikidataQids.BigCity) ||
        HasInstanceOf(WikidataQids.Country) ||
        HasInstanceOf(WikidataQids.HumanSettlement) ||
        HasInstanceOf(WikidataQids.Asteroid) ||
        HasInstanceOf(WikidataQids.Crater);

    public bool IsPublicationWork =>
        HasInstanceOf(WikidataQids.WrittenWork) ||
        HasInstanceOf(WikidataQids.LiteraryWork) ||
        HasInstanceOf(WikidataQids.Book) ||
        HasInstanceOf(WikidataQids.AcademicJournal) ||
        HasInstanceOf(WikidataQids.ReferenceWork) ||
        HasInstanceOf(WikidataQids.AcademicWork);

    public bool IsBranchOfMathematics => HasInstanceOf(WikidataQids.BranchOfMathematics);

    public bool IsTheoremOrConjecture =>
        HasInstanceOf(WikidataQids.Theorem) || HasInstanceOf(WikidataQids.Conjecture);

    public bool IsAxiomaticSystem => HasInstanceOf(WikidataQids.AxiomaticSystem);

    public bool IsMathematicalProperty => HasInstanceOf(WikidataQids.MathematicalProperty);

    public bool IsSoftware => HasInstanceOf(WikidataQids.Software);

    public bool IsNonDomainPersonRelationTarget =>
        IsHuman ||
        IsGeographicOrAstronomical ||
        HasInstanceOf(WikidataQids.University) ||
        HasInstanceOf(WikidataQids.Organization) ||
        HasInstanceOf(WikidataQids.Award);
}
