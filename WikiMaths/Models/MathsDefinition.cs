namespace WikiMaths.Models;

/// <summary>
/// Classifies how a mathematical definition specifies a term.
/// </summary>
public enum DefinitionKind
{
    Informal = 0,
    ByAxiomatisation = 1,
    ByConstruction = 2,
    ByProperty = 3,
    ByRecursion = 4,
    ByUniversalProperty = 5,
    ByEquivalence = 6,
    FormalStatement = 7,
    Other = 8
}

/// <summary>
/// A single definition of a <see cref="MathsTerm"/>; a term may have multiple definitions
/// (e.g. an informal gloss, an axiomatisation, a set-theoretic construction, and equivalent characterisations).
/// </summary>
public sealed record MathsDefinition(
    DefinitionKind Kind,
    string? Label,
    string PlainText,
    string MarkdownText,
    IReadOnlyList<string> Axioms,
    IReadOnlyList<string> MarkdownAxioms,
    string? SourceSection = null);
