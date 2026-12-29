using Serilog;
using Serilog.Events;
using Serilog.Sinks.InMemory;
using Serilog.Sinks.InMemory.Assertions;
using WikiMaths.Models;
using WikiMaths.Ports.Primary;
using WikiMaths.Roles;
using WikiMaths.ExternalRequiredAdapters.Logging;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class DictionaryBuilderRoleTests
{
    [Fact]
    public async Task BuildAsync_FromRealMathematicsSeed_BuildsAreasAndTermsAcrossDualInMemorySqlite()
    {
        var fakeWiki = FakeWikipediaAdapter.LoadAllRealFixtures();
        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        await using var store = new InMemorySqliteDictionaryAdapter(logger);
        var rateLimiter = new RecordingRateLimiter();
        var observer = new CapturingProgressObserver();
        var classifier = new MathTermClassifier();

        IDictionaryBuilder builder = new DictionaryBuilderRole(
            fakeWiki,
            store,
            rateLimiter,
            observer,
            new FakePageClassifier(),
            new MathAreaExtractor(classifier),
            new MathTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            logger);

        var options = new DictionaryBuildOptions(
            Seeds: [SeedPageFragment.DefaultAreasOfMathematics],
            Credentials: new WikipediaCredentials("TestUser", "SecretPass"),
            MaxTerms: 5,
            MaxDepth: 2);

        var summary = await builder.BuildAsync(options);

        Assert.False(summary.WasResumed);
        Assert.False(summary.WasCancelled);
        Assert.True(summary.AreasCovered >= 7);
        Assert.True(summary.TermsCovered >= 1);
        Assert.True(rateLimiter.WaitCount > 1);
        Assert.Single(fakeWiki.AuthenticatedCredentials);
        Assert.Equal("TestUser", fakeWiki.AuthenticatedCredentials[0].Username);

        Assert.Equal(await store.PrimaryStore.CountAreasAsync(), await store.SecondaryStore.CountAreasAsync());
        Assert.True(await store.PrimaryStore.CountAreasAsync() >= 7);
        Assert.Equal(await store.PrimaryStore.CountTermsAsync(), await store.SecondaryStore.CountTermsAsync());
        Assert.True(await store.PrimaryStore.CountTermsAsync() >= 1);

        // Verify progress observability received live snapshots
        Assert.NotEmpty(observer.Snapshots);
        Assert.NotNull(observer.CompletedSummary);
        Assert.Contains(observer.Snapshots, s => s.AreasCovered == 7);

        // Verify Serilog logs with Serilog.Sinks.InMemory.Assertions:
        // Start and Stop lifecycle events logged even when default level is Warning
        sink.Should()
            .HaveMessage("WikiMaths starting dictionary build. RunId={RunId}, Seeds={Seeds}, MaxTerms={MaxTerms}, MaxDepth={MaxDepth}")
            .Appearing().Once();
        sink.Should()
            .HaveMessage("WikiMaths stopped after completing run. RunId={RunId}, AreasCovered={AreasCovered}, TermsCovered={TermsCovered}, PendingTerms={PendingTerms}, ElapsedMs={ElapsedMs}")
            .Appearing().Once();
    }

    [Fact]
    public async Task BuildAsync_InterruptedWithCancellation_SavesBookmarkAndResumesWithoutReScraping()
    {
        var fakeWiki = FakeWikipediaAdapter.LoadAllRealFixtures();
        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        await using var store = new InMemorySqliteDictionaryAdapter(logger);
        var classifier = new MathTermClassifier();

        // First run: seed directly with Group, Vector space, Metric space; cancel right after 2nd term slot!
        using var cts = new CancellationTokenSource();
        var firstLimiter = new RecordingRateLimiter(onSlotAcquired: count =>
        {
            if (count == 2)
            {
                cts.Cancel();
            }
        });
        var firstObserver = new CapturingProgressObserver();

        IDictionaryBuilder firstBuilder = new DictionaryBuilderRole(
            fakeWiki,
            store,
            firstLimiter,
            firstObserver,
            new FakePageClassifier(),
            new MathAreaExtractor(classifier),
            new MathTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            logger);

        var seeds = new[]
        {
            new SeedPageFragment("Group (mathematics)", null, SeedKind.Term),
            new SeedPageFragment("Vector space", null, SeedKind.Term),
            new SeedPageFragment("Metric space", null, SeedKind.Term)
        };

        var firstSummary = await firstBuilder.BuildAsync(
            new DictionaryBuildOptions(seeds, new WikipediaCredentials(null, null), MaxTerms: 10, MaxDepth: 0),
            cts.Token);

        Assert.True(firstSummary.WasCancelled);
        Assert.NotNull(firstObserver.CancelledSummary);

        var bookmark = await store.LoadBookmarkAsync();
        Assert.NotNull(bookmark);
        Assert.True(bookmark!.IsInitialized);

        // Second run: resume from saved bookmark without resetting
        var secondLimiter = new RecordingRateLimiter();
        var secondObserver = new CapturingProgressObserver();
        IDictionaryBuilder secondBuilder = new DictionaryBuilderRole(
            fakeWiki,
            store,
            secondLimiter,
            secondObserver,
            new FakePageClassifier(),
            new MathAreaExtractor(classifier),
            new MathTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            logger);

        var secondSummary = await secondBuilder.BuildAsync(
            new DictionaryBuildOptions(seeds, new WikipediaCredentials(null, null), MaxTerms: 10, MaxDepth: 0));

        Assert.True(secondSummary.WasResumed);
        Assert.False(secondSummary.WasCancelled);
        Assert.NotNull(await store.GetTermAsync("Group (mathematics)"));
        Assert.NotNull(await store.GetTermAsync("Vector space"));
        Assert.NotNull(await store.GetTermAsync("Metric space"));

        // Assert Serilog captured Start -> Stop(Cancelled) -> Restart/Resume -> Stop(Completed)
        sink.Should()
            .HaveMessage("WikiMaths stopped due to cancellation; bookmark saved for resumption. RunId={RunId}, AreasCovered={AreasCovered}, TermsCovered={TermsCovered}, PendingTerms={PendingTerms}, ElapsedMs={ElapsedMs}")
            .Appearing().Once();
        sink.Should()
            .HaveMessage("WikiMaths restarting/resuming from bookmark. RunId={RunId}, CompletedAreas={CompletedAreas}, CompletedTerms={CompletedTerms}, PendingSeeds={PendingSeeds}, PendingTerms={PendingTerms}")
            .Appearing().Once();
    }

    [Fact]
    public async Task BuildAsync_WhenGatewayFailsOrPageMissing_LogsErrorAndWarningWithFullContext()
    {
        var fakeWiki = FakeWikipediaAdapter.LoadAllRealFixtures();
        fakeWiki.ThrowOnPage("Broken term");

        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        // Verify non-lifecycle Information logs are suppressed under default Warning level
        logger.Information("This non-lifecycle informational message should be filtered out.");

        await using var store = new InMemorySqliteDictionaryAdapter(logger);
        var classifier = new MathTermClassifier();
        var builder = new DictionaryBuilderRole(
            fakeWiki,
            store,
            new RecordingRateLimiter(),
            new CapturingProgressObserver(),
            new FakePageClassifier(),
            new MathAreaExtractor(classifier),
            new MathTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            logger);

        // Pre-seed bookmark with one failing term and one missing term
        await store.InitializeAsync();
        await store.SaveBookmarkAsync(new CrawlBookmark
        {
            RunId = "ctx-test-run",
            IsInitialized = true,
            PendingTerms =
            [
                new TermWorkItem("Broken term", "Algebra", 1),
                new TermWorkItem("Missing math term xyz", "Geometry", 2)
            ]
        });

        await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds: [],
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 5,
            MaxDepth: 0));

        // Non-lifecycle Info log must be filtered out under default Warning config
        Assert.DoesNotContain(sink.LogEvents, e => e.MessageTemplate.Text.Contains("filtered out"));

        // Error log has full structured context
        sink.Should()
            .HaveMessage("Failed fetching Wikipedia page for term. RunId={RunId}, PageTitle={PageTitle}, SourceArea={SourceArea}, Depth={Depth}, CompletedTerms={CompletedTerms}, PendingTerms={PendingTerms}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Error)
            .WithProperty("RunId").WithValue("ctx-test-run")
            .WithProperty("PageTitle").WithValue("Broken term")
            .WithProperty("SourceArea").WithValue("Algebra");

        // Warning log for missing page has full structured context
        sink.Should()
            .HaveMessage("Wikipedia page not found for referenced term. RunId={RunId}, PageTitle={PageTitle}, SourceArea={SourceArea}, Depth={Depth}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Warning)
            .WithProperty("PageTitle").WithValue("Missing math term xyz")
            .WithProperty("SourceArea").WithValue("Geometry");
    }
}
