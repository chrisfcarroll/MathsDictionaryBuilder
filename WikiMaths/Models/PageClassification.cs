namespace WikiMaths.Models;

public enum PageKind
{
    MathObject = 0,
    MathOperation = 1,
    MathProperty = 2,
    MathRelationship = 3,
    MathTheorem = 4,
    Area = 5,
    Person = 6,
    Publication = 7,
    OtherTopic = 8,
    Irrelevancy = 9
}

public enum TermKind
{
    Object = 0,
    Operation = 1,
    Property = 2,
    Relationship = 3,
    Theorem = 4
}

public sealed record PageClassification(
    PageKind Kind,
    double Confidence,
    string ClassifierName,
    string? Reason = null)
{
    public bool IsMathTerm => Kind is
        PageKind.MathObject or
        PageKind.MathOperation or
        PageKind.MathProperty or
        PageKind.MathRelationship or
        PageKind.MathTheorem;

    public TermKind ToTermKind() => Kind switch
    {
        PageKind.MathObject => TermKind.Object,
        PageKind.MathOperation => TermKind.Operation,
        PageKind.MathProperty => TermKind.Property,
        PageKind.MathRelationship => TermKind.Relationship,
        PageKind.MathTheorem => TermKind.Theorem,
        _ => throw new InvalidOperationException($"PageKind '{Kind}' is not a mathematical term.")
    };
}
