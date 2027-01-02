using System.Text.Json.Serialization;

namespace WikiMaths.Models;

public sealed class GoldBenchmarkSuite
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("version")]
    public string Version { get; set; } = "1.0";

    [JsonPropertyName("description")]
    public string Description { get; set; } = string.Empty;

    [JsonPropertyName("entries")]
    public List<GoldBenchmarkEntry> Entries { get; set; } = [];
}

public sealed class GoldBenchmarkEntry
{
    [JsonPropertyName("pageTitle")]
    public string PageTitle { get; set; } = string.Empty;

    [JsonPropertyName("expectedPageKind")]
    public string ExpectedPageKind { get; set; } = string.Empty;

    [JsonPropertyName("expectAxioms")]
    public bool? ExpectAxioms { get; set; }

    [JsonPropertyName("expectedDefinitionKinds")]
    public List<string> ExpectedDefinitionKinds { get; set; } = [];

    [JsonPropertyName("notes")]
    public string? Notes { get; set; }
}

public sealed record GoldBenchmarkCaseResult(
    string PageTitle,
    PageKind ExpectedKind,
    PageKind PredictedKind,
    double Confidence,
    string ClassifierSource,
    string? WikidataQid,
    bool? ExpectAxioms,
    int ExtractedAxiomCount,
    IReadOnlyList<DefinitionKind> ExpectedDefinitionKinds,
    IReadOnlyList<DefinitionKind> ExtractedDefinitionKinds)
{
    public bool IsKindCorrect => ExpectedKind == PredictedKind;

    public bool? IsAxiomExpectationMet => ExpectAxioms.HasValue
        ? (ExpectAxioms.Value ? ExtractedAxiomCount > 0 : ExtractedAxiomCount == 0)
        : null;

    public bool? AreExpectedDefinitionKindsPresent => ExpectedDefinitionKinds.Count > 0
        ? ExpectedDefinitionKinds.All(k => ExtractedDefinitionKinds.Contains(k))
        : null;
}

public sealed record GoldClassMetrics(
    PageKind Kind,
    int Support,
    int TruePositives,
    int FalsePositives,
    int FalseNegatives)
{
    public double Precision => TruePositives + FalsePositives == 0
        ? 0.0
        : (double)TruePositives / (TruePositives + FalsePositives);

    public double Recall => TruePositives + FalseNegatives == 0
        ? 0.0
        : (double)TruePositives / (TruePositives + FalseNegatives);

    public double F1 => Precision + Recall == 0.0
        ? 0.0
        : 2.0 * Precision * Recall / (Precision + Recall);
}

public sealed record GoldBenchmarkReport(
    string SuiteName,
    int TotalEvaluated,
    int CorrectKinds,
    double OverallAccuracy,
    double MacroF1,
    int AxiomChecksTotal,
    int AxiomChecksPassed,
    int DefinitionKindChecksTotal,
    int DefinitionKindChecksPassed,
    IReadOnlyList<GoldClassMetrics> PerClassMetrics,
    IReadOnlyList<GoldBenchmarkCaseResult> Results);
