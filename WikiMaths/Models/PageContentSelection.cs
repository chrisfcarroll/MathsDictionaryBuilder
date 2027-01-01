namespace WikiMaths.Models;

/// <summary>
/// Block-ID selection returned by a semantic extractor over parsed Wikipedia DOM blocks.
/// Prose and Markdown hyperlinks are always reconstructed deterministically from the selected blocks.
/// </summary>
public sealed record PageContentSelection(
    IReadOnlyList<int> InformalBlockIds,
    IReadOnlyList<int> FormalBlockIds,
    IReadOnlyList<int> AxiomBlockIds,
    IReadOnlyList<int> OperationBlockIds,
    string ExtractorName)
{
    public bool HasAnySelection =>
        InformalBlockIds.Count > 0 ||
        FormalBlockIds.Count > 0 ||
        AxiomBlockIds.Count > 0 ||
        OperationBlockIds.Count > 0;
}
