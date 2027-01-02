using System.Text.Json;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Models;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class GoldBenchmarkTests
{
    [Fact]
    public void Gold100BenchmarkJson_IsValidHas100UniqueEntriesAndCoversAllTwelveClasses()
    {
        var repoRoot = FindRepoRoot();
        var path = Path.Combine(repoRoot, "benchmarks", "gold-100.json");
        Assert.True(File.Exists(path), $"Expected locked benchmark at {path}");

        var json = File.ReadAllText(path);
        var suite = JsonSerializer.Deserialize(json, AdapterJsonContext.Default.GoldBenchmarkSuite);

        Assert.NotNull(suite);
        Assert.Equal(100, suite!.Entries.Count);

        var uniqueTitles = suite.Entries
            .Select(e => MathsTerm.NormalizeKey(e.PageTitle))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        Assert.Equal(100, uniqueTitles);

        var representedKinds = new HashSet<PageKind>();
        foreach (var entry in suite.Entries)
        {
            Assert.True(
                PageFeatureBuilder.TryParsePageKind(entry.ExpectedPageKind, out var kind),
                $"Invalid expectedPageKind '{entry.ExpectedPageKind}' on '{entry.PageTitle}'");
            representedKinds.Add(kind);

            foreach (var defKind in entry.ExpectedDefinitionKinds)
            {
                Assert.True(
                    Enum.TryParse<DefinitionKind>(defKind, ignoreCase: true, out _),
                    $"Invalid DefinitionKind '{defKind}' on '{entry.PageTitle}'");
            }
        }

        Assert.Equal(Enum.GetValues<PageKind>().Length, representedKinds.Count);
    }

    [Fact]
    public async Task GoldBenchmarkEvaluator_EvaluatesRealFixturesAndProducesFormattedReport()
    {
        var repoRoot = FindRepoRoot();
        var json = File.ReadAllText(Path.Combine(repoRoot, "benchmarks", "gold-100.json"));
        var suite = JsonSerializer.Deserialize(json, AdapterJsonContext.Default.GoldBenchmarkSuite)!;

        var fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();
        var pagesByTitle = new Dictionary<string, WikipediaPageContent>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in suite.Entries)
        {
            if (fixtures.TryGet(entry.PageTitle, out var page))
            {
                pagesByTitle[MathsTerm.NormalizeKey(entry.PageTitle)] = page;
            }
        }

        Assert.True(pagesByTitle.Count >= 18, $"Expected >=18 gold entries in offline fixtures, found {pagesByTitle.Count}");

        var baseClassifier = new MathsTermClassifier();
        var evaluator = new GoldBenchmarkEvaluator(
            new HeuristicPageClassifierAdapter(baseClassifier),
            new MathsTermExtractor(baseClassifier));

        var report = await evaluator.EvaluateAsync(suite, pagesByTitle);
        var formatted = GoldBenchmarkEvaluator.FormatReport(report);

        Assert.Equal(pagesByTitle.Count, report.TotalEvaluated);
        Assert.Equal(1.0, report.OverallAccuracy, 3);
        Assert.Equal(1.0, report.MacroF1, 3);
        Assert.Equal(report.AxiomChecksTotal, report.AxiomChecksPassed);
        Assert.Equal(report.DefinitionKindChecksTotal, report.DefinitionKindChecksPassed);
        Assert.Contains("Gold Benchmark Report:", formatted);
        Assert.Contains("Macro-F1:", formatted);
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "WikiMaths.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate WikiMaths.slnx above test output directory.");
    }
}
