using System.Diagnostics;
using Serilog;
using Serilog.Core;
using WikiMaths.Models;
using WikiMaths.Ports.Primary;
using WikiMaths.Roles;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

[CollectionDefinition("WikipediaIntegration", DisableParallelization = true)]
public sealed class WikipediaIntegrationCollection;

[Collection("WikipediaIntegration")]
public sealed class IntegrationTests
{
    [Fact]
    public async Task LiveWikipedia_SeedExtractDualSqliteAndResume_CompletesWithinBudgetAndFewSeconds()
    {
        var sw = Stopwatch.StartNew();
        var tempRoot = Path.Combine(Path.GetTempPath(), $"wikimaths_int_{Guid.NewGuid():N}");
        var db1 = Path.Combine(tempRoot, "data", "wikimaths.db");
        var db2 = Path.Combine(tempRoot, "data2", "wikimaths.db");

        try
        {
            var wikiConfig = new WikipediaConfig
            {
                MinRequestIntervalMs = 150,
                UserAgent = "WikiMathsIntegrationTest/1.0 (+https://github.com/local/WikiMaths)"
            };

            using var rateLimiter = new WikipediaRateLimiter(TimeSpan.FromMilliseconds(wikiConfig.MinRequestIntervalMs));
            using var realWikipedia = new WikipediaApiAdapter(wikiConfig, rateLimiter, Logger.None);
            var budgetedGateway = new BudgetedWikipediaGateway(realWikipedia);

            await using var dualStore = new DualSqliteMathsDictionaryAdapter(db1, db2, Logger.None);
            var classifier = new MathsTermClassifier();
            var pageClassifier = new HeuristicPageClassifierAdapter(classifier);
            var areaExtractor = new MathsAreaExtractor(classifier);
            var termExtractor = new MathsTermExtractor(classifier);
            var entityExtractor = new DomainEntityExtractor(classifier);
            var observer = new CapturingProgressObserver();

            IDictionaryBuilder builder = new DictionaryBuilderRole(
                budgetedGateway,
                dualStore,
                rateLimiter,
                observer,
                pageClassifier,
                areaExtractor,
                termExtractor,
                entityExtractor,
                Logger.None);

            // Run 1: Seed from live https://en.wikipedia.org/wiki/Mathematics#Areas_of_mathematics + scrape first 2 terms (~3-4 calls)
            var run1 = await builder.BuildAsync(new DictionaryBuildOptions(
                Seeds: [SeedPageFragment.DefaultAreasOfMathematics],
                Credentials: new WikipediaCredentials(null, null),
                MaxTerms: 2,
                MaxDepth: 1));

            Assert.False(run1.WasResumed);
            Assert.False(run1.WasCancelled);
            Assert.True(run1.AreasCovered >= 5, $"Expected >=5 areas under Mathematics#Areas_of_mathematics, got {run1.AreasCovered}");
            Assert.Equal(2, run1.TermsCovered);

            // Run 2: Resume from saved bookmark in dual SQLite and scrape 1 more term (~1-2 calls)
            var run2 = await builder.BuildAsync(new DictionaryBuildOptions(
                Seeds: [SeedPageFragment.DefaultAreasOfMathematics],
                Credentials: new WikipediaCredentials(null, null),
                MaxTerms: 1,
                MaxDepth: 1));

            Assert.True(run2.WasResumed);
            Assert.Equal(3, run2.TermsCovered);

            // Verify BOTH separate SQLite files on disk have all areas, terms, and bookmark
            await using var checkDb1 = new SqliteMathsDictionaryStore(db1);
            await using var checkDb2 = new SqliteMathsDictionaryStore(db2);
            Assert.Equal(run2.AreasCovered, await checkDb1.CountAreasAsync());
            Assert.Equal(run2.AreasCovered, await checkDb2.CountAreasAsync());
            Assert.Equal(3, await checkDb1.CountTermsAsync());
            Assert.Equal(3, await checkDb2.CountTermsAsync());

            var scrapedTerms = await checkDb1.GetAllTermsAsync();
            Assert.All(scrapedTerms, t =>
            {
                Assert.False(string.IsNullOrWhiteSpace(t.TextDefinition));
                Assert.False(string.IsNullOrWhiteSpace(t.MarkdownDefinition));
                Assert.False(string.IsNullOrWhiteSpace(t.GlossOrLeadSection));
                Assert.False(string.IsNullOrWhiteSpace(t.TableOfContentsMarkdown));
            });

            // Direct live verification of Group (mathematics) extraction (1 call)
            await rateLimiter.WaitForSlotAsync();
            var liveGroup = await budgetedGateway.FetchPageAsync("Group (mathematics)");
            Assert.NotNull(liveGroup);
            var groupTerm = termExtractor.Extract(liveGroup!);
            Assert.Contains("binary operation", groupTerm.TextDefinition, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("](https://en.wikipedia.org/wiki/", groupTerm.MarkdownDefinition);
            Assert.True(groupTerm.Axioms.Count >= 3);

            sw.Stop();
            Assert.True(
                IntegrationCallBudget.TotalCalls <= IntegrationCallBudget.MaxWikipediaCalls,
                $"Exceeded 20-call budget: {IntegrationCallBudget.TotalCalls}");
            Assert.True(
                sw.Elapsed < TimeSpan.FromSeconds(15),
                $"Integration test took too long: {sw.Elapsed}");
        }
        finally
        {
            if (Directory.Exists(tempRoot))
            {
                Directory.Delete(tempRoot, recursive: true);
            }
        }
    }
}
