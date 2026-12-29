namespace WikiMaths.Models;

public enum PageKind
{
    InformalMathsObject = 0,
    DefinedMathsObject = 1,
    AxiomatisedStructure = 2,
    MathsOperation = 3,
    MathsProperty = 4,
    MathsRelationship = 5,
    MathsTheorem = 6,
    Area = 7,
    Person = 8,
    Publication = 9,
    OtherTopic = 10,
    Irrelevancy = 11
}

public enum TermKind
{
    InformalObject = 0,
    DefinedObject = 1,
    AxiomatisedStructure = 2,
    Operation = 3,
    Property = 4,
    Relationship = 5,
    Theorem = 6
}

public enum DefinitionForm
{
    InformalOnly = 0,
    Formal = 1,
    Axiomatised = 2,
    FormalAndAxiomatised = 3
}

public sealed record PageClassification(
    PageKind Kind,
    double Confidence,
    string ClassifierName,
    string? Reason = null)
{
    public bool IsMathsTerm => Kind is
        PageKind.InformalMathsObject or
        PageKind.DefinedMathsObject or
        PageKind.AxiomatisedStructure or
        PageKind.MathsOperation or
        PageKind.MathsProperty or
        PageKind.MathsRelationship or
        PageKind.MathsTheorem;

    public TermKind ToTermKind() => Kind switch
    {
        PageKind.InformalMathsObject => TermKind.InformalObject,
        PageKind.DefinedMathsObject => TermKind.DefinedObject,
        PageKind.AxiomatisedStructure => TermKind.AxiomatisedStructure,
        PageKind.MathsOperation => TermKind.Operation,
        PageKind.MathsProperty => TermKind.Property,
        PageKind.MathsRelationship => TermKind.Relationship,
        PageKind.MathsTheorem => TermKind.Theorem,
        _ => throw new InvalidOperationException($"PageKind '{Kind}' is not a mathematical term.")
    };
}
