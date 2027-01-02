using System.Globalization;
using System.Text;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Roles;

/// <summary>
/// Evaluates any <see cref="IPageClassifier"/> and <see cref="MathsTermExtractor"/> (plus optional
/// <see cref="IPageContentExtractor"/>) against a locked <see cref="GoldBenchmarkSuite"/>.
/// </summary>
public sealed class GoldBenchmarkEvaluator
{
    private readonly IPageClassifier _classifier;
    private readonly MathsTermExtractor _termExtractor;
    private readonly IPageContentExtractor? _contentExtractor;

    public GoldBenchmarkEvaluator(
        IPageClassifier classifier,
        MathsTermExtractor termExtractor,
        IPageContentExtractor? contentExtractor = null)
    {
        _classifier = classifier;
        _termExtractor = termExtractor;
        _contentExtractor = contentExtractor;
    }

    public async Task<GoldBenchmarkReport> EvaluateAsync(
        GoldBenchmarkSuite suite,
        IReadOnlyDictionary<string, WikipediaPageContent> pagesByTitle,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(suite);
        ArgumentNullException.ThrowIfNull(pagesByTitle);

        var results = new List<GoldBenchmarkCaseResult>(suite.Entries.Count);

        foreach (var entry in suite.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!PageFeatureBuilder.TryParsePageKind(entry.ExpectedPageKind, out var expectedKind))
            {
                throw new InvalidOperationException(
                    $"Invalid expectedPageKind '{entry.ExpectedPageKind}' for benchmark entry '{entry.PageTitle}'.");
            }

            if (!pagesByTitle.TryGetValue(MathsTerm.NormalizeKey(entry.PageTitle), out var page))
            {
                continue;
            }

            var classification = await _classifier.ClassifyAsync(page, cancellationToken).ConfigureAwait(false);
            var extractedAxiomCount = 0;
            IReadOnlyList<DefinitionKind> extractedDefKinds = [];

            if (classification.IsMathsTerm)
            {
                var termKind = classification.ToTermKind();
                MathsTerm term;
                if (_contentExtractor is not null)
                {
                    var docBlocks = WikipediaHtmlParser.ParseDocumentBlocks(page);
                    var selection = await _contentExtractor
                        .SelectTermBlocksAsync(page, termKind, docBlocks, cancellationToken)
                        .ConfigureAwait(false);
                    term = selection is { HasAnySelection: true }
                        ? _termExtractor.ExtractFromSelection(page, docBlocks, selection, kind: termKind)
                        : _termExtractor.Extract(page, kind: termKind);
                }
                else
                {
                    term = _termExtractor.Extract(page, kind: termKind);
                }

                extractedAxiomCount = term.Axioms.Count;
                extractedDefKinds = term.Definitions.Select(d => d.Kind).Distinct().ToList();
            }

            var expectedDefKinds = entry.ExpectedDefinitionKinds
                .Select(k => Enum.TryParse<DefinitionKind>(k, ignoreCase: true, out var parsed)
                    ? parsed
                    : throw new InvalidOperationException($"Invalid DefinitionKind '{k}' in entry '{entry.PageTitle}'."))
                .ToList();

            results.Add(new GoldBenchmarkCaseResult(
                PageTitle: entry.PageTitle,
                ExpectedKind: expectedKind,
                PredictedKind: classification.Kind,
                Confidence: classification.Confidence,
                ClassifierSource: classification.ClassifierName,
                WikidataQid: page.WikidataQid,
                ExpectAxioms: entry.ExpectAxioms,
                ExtractedAxiomCount: extractedAxiomCount,
                ExpectedDefinitionKinds: expectedDefKinds,
                ExtractedDefinitionKinds: extractedDefKinds));
        }

        var allKinds = Enum.GetValues<PageKind>();
        var perClass = new List<GoldClassMetrics>(allKinds.Length);
        foreach (var kind in allKinds)
        {
            var tp = results.Count(r => r.ExpectedKind == kind && r.PredictedKind == kind);
            var fp = results.Count(r => r.ExpectedKind != kind && r.PredictedKind == kind);
            var fn = results.Count(r => r.ExpectedKind == kind && r.PredictedKind != kind);
            var support = results.Count(r => r.ExpectedKind == kind);
            perClass.Add(new GoldClassMetrics(kind, support, tp, fp, fn));
        }

        var supportedClasses = perClass.Where(m => m.Support > 0).ToList();
        var macroF1 = supportedClasses.Count == 0
            ? 0.0
            : supportedClasses.Average(m => m.F1);

        var correctKinds = results.Count(r => r.IsKindCorrect);
        var accuracy = results.Count == 0 ? 0.0 : (double)correctKinds / results.Count;

        var axiomChecks = results.Where(r => r.IsAxiomExpectationMet.HasValue).ToList();
        var defKindChecks = results.Where(r => r.AreExpectedDefinitionKindsPresent.HasValue).ToList();

        return new GoldBenchmarkReport(
            SuiteName: suite.Name,
            TotalEvaluated: results.Count,
            CorrectKinds: correctKinds,
            OverallAccuracy: accuracy,
            MacroF1: macroF1,
            AxiomChecksTotal: axiomChecks.Count,
            AxiomChecksPassed: axiomChecks.Count(r => r.IsAxiomExpectationMet == true),
            DefinitionKindChecksTotal: defKindChecks.Count,
            DefinitionKindChecksPassed: defKindChecks.Count(r => r.AreExpectedDefinitionKindsPresent == true),
            PerClassMetrics: perClass,
            Results: results);
    }

    public static string FormatReport(GoldBenchmarkReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"=== Gold Benchmark Report: {report.SuiteName} ===");
        sb.AppendLine(string.Format(
            CultureInfo.InvariantCulture,
            "Classification: {0}/{1} ({2:P1}) | Macro-F1: {3:P1}",
            report.CorrectKinds,
            report.TotalEvaluated,
            report.OverallAccuracy,
            report.MacroF1));

        if (report.AxiomChecksTotal > 0)
        {
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "Axiom Presence: {0}/{1} ({2:P1})",
                report.AxiomChecksPassed,
                report.AxiomChecksTotal,
                (double)report.AxiomChecksPassed / report.AxiomChecksTotal));
        }

        if (report.DefinitionKindChecksTotal > 0)
        {
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "DefinitionKind: {0}/{1} ({2:P1})",
                report.DefinitionKindChecksPassed,
                report.DefinitionKindChecksTotal,
                (double)report.DefinitionKindChecksPassed / report.DefinitionKindChecksTotal));
        }

        sb.AppendLine();
        sb.AppendLine("Per-Class Metrics:");
        foreach (var m in report.PerClassMetrics.Where(m => m.Support > 0 || m.FalsePositives > 0))
        {
            sb.AppendLine(string.Format(
                CultureInfo.InvariantCulture,
                "  {0,-22} support={1,2}  TP={2,2} FP={3,2} FN={4,2}  P={5:P0}  R={6:P0}  F1={7:P0}",
                m.Kind,
                m.Support,
                m.TruePositives,
                m.FalsePositives,
                m.FalseNegatives,
                m.Precision,
                m.Recall,
                m.F1));
        }

        var misses = report.Results.Where(r => !r.IsKindCorrect).ToList();
        if (misses.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"Misclassifications ({misses.Count}):");
            foreach (var miss in misses)
            {
                sb.AppendLine($"  - {miss.PageTitle}: expected={miss.ExpectedKind}, got={miss.PredictedKind} ({miss.ClassifierSource}, qid={miss.WikidataQid ?? "none"})");
            }
        }

        var axiomMisses = report.Results.Where(r => r.IsAxiomExpectationMet == false).ToList();
        if (axiomMisses.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"Axiom Expectation Misses ({axiomMisses.Count}):");
            foreach (var miss in axiomMisses)
            {
                sb.AppendLine($"  - {miss.PageTitle}: expectAxioms={miss.ExpectAxioms}, extracted={miss.ExtractedAxiomCount}");
            }
        }

        var defMisses = report.Results.Where(r => r.AreExpectedDefinitionKindsPresent == false).ToList();
        if (defMisses.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine($"DefinitionKind Misses ({defMisses.Count}):");
            foreach (var miss in defMisses)
            {
                sb.AppendLine($"  - {miss.PageTitle}: expected=[{string.Join(", ", miss.ExpectedDefinitionKinds)}], got=[{string.Join(", ", miss.ExtractedDefinitionKinds)}]");
            }
        }

        return sb.ToString();
    }
}
