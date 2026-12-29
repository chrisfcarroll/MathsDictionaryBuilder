using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.InMemory;
using Serilog.Sinks.InMemory.Assertions;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.ExternalRequiredAdapters.Logging;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class SqliteAndDualStoreTests
{
    [Fact]
    public async Task DualSqliteAdapter_WritesReplicateToTwoSeparateDatabaseFiles()
    {
        var root = Path.Combine(Path.GetTempPath(), $"wikimaths_dual_{Guid.NewGuid():N}");
        var db1 = Path.Combine(root, "data", "wikimaths.db");
        var db2 = Path.Combine(root, "data2", "wikimaths.db");

        try
        {
            await using var dual = new DualSqliteMathDictionaryAdapter(db1, db2, Logger.None);
            await dual.InitializeAsync();

            var term = CreateSampleTerm("Group (mathematics)");
            var area = CreateSampleArea("Algebra");
            var bookmark = new CrawlBookmark
            {
                RunId = "run-123",
                IsInitialized = true,
                PendingTerms = [new TermWorkItem("Ring (mathematics)", "Algebra", 1)],
                CompletedTerms = ["Group (mathematics)"],
                CompletedAreas = [area.Key]
            };

            await dual.UpsertTermAsync(term);
            await dual.UpsertAreaAsync(area);
            await dual.SaveBookmarkAsync(bookmark);

            Assert.True(File.Exists(db1));
            Assert.True(File.Exists(db2));

            // Open each SQLite DB independently to prove BOTH contain all records
            await using var check1 = new SqliteMathDictionaryStore(db1);
            await using var check2 = new SqliteMathDictionaryStore(db2);

            var t1 = await check1.GetTermAsync("Group (mathematics)");
            var t2 = await check2.GetTermAsync("Group (mathematics)");
            Assert.NotNull(t1);
            Assert.NotNull(t2);
            Assert.Equal(term.MarkdownDefinition, t1!.MarkdownDefinition);
            Assert.Equal(term.MarkdownDefinition, t2!.MarkdownDefinition);
            Assert.Equal(term.Axioms, t1.Axioms);
            Assert.Equal(term.Axioms, t2.Axioms);

            var a1 = await check1.GetAreaAsync(area.Key);
            var a2 = await check2.GetAreaAsync(area.Key);
            Assert.NotNull(a1);
            Assert.NotNull(a2);
            Assert.Equal(area.BaseTerms, a1!.BaseTerms);
            Assert.Equal(area.BaseTerms, a2!.BaseTerms);

            var b1 = await check1.LoadBookmarkAsync();
            var b2 = await check2.LoadBookmarkAsync();
            Assert.Equal("run-123", b1?.RunId);
            Assert.Equal("run-123", b2?.RunId);
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    [Fact]
    public void DualSqliteAdapter_SamePathForBothDatabases_ThrowsArgumentException()
    {
        var samePath = Path.Combine(Path.GetTempPath(), $"same_{Guid.NewGuid():N}.db");
        Assert.Throws<ArgumentException>(() => new DualSqliteMathDictionaryAdapter(samePath, samePath, Logger.None));
    }

    [Fact]
    public async Task DualSqliteAdapter_PrimaryReadFailure_FallsBackToSecondaryAndLogsWarningWithContext()
    {
        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        await using var healthySecondary = SqliteMathDictionaryStore.CreateInMemory();
        await healthySecondary.InitializeAsync();
        await healthySecondary.UpsertTermAsync(CreateSampleTerm("Prime number"));

        var failingPrimary = new FailingReadStore();
        await using var dual = new DualSqliteMathDictionaryAdapter(
            failingPrimary,
            healthySecondary,
            "/fake/primary/wikimaths.db",
            healthySecondary.Location,
            logger);

        var loaded = await dual.GetTermAsync("Prime number");

        Assert.NotNull(loaded);
        Assert.Equal("Prime number", loaded!.PageTitle);

        sink.Should()
            .HaveMessage("Primary SQLite database read failed; falling back to secondary database. Operation={Operation}, EntityKey={EntityKey}, PrimaryPath={PrimaryPath}, SecondaryPath={SecondaryPath}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Warning)
            .WithProperty("Operation").WithValue("GetTerm")
            .WithProperty("EntityKey").WithValue("Prime number");
    }

    private static MathTerm CreateSampleTerm(string title) => new MathObject(
        PageTitle: title,
        DisplayName: title,
        WikipediaUrl: MathTerm.BuildWikipediaUrl(title),
        TextDefinition: "A sample mathematical definition.",
        MarkdownDefinition: "A sample [mathematical](https://en.wikipedia.org/wiki/Mathematics) definition.",
        Axioms: ["Associativity: (a*b)*c = a*(b*c)"],
        MarkdownAxioms: ["[Associativity](https://en.wikipedia.org/wiki/Associative_property): (a*b)*c = a*(b*c)"],
        Operations: ["Binary operation"],
        MarkdownOperations: ["[Binary operation](https://en.wikipedia.org/wiki/Binary_operation)"],
        GlossOrLeadSection: "Short gloss.",
        IsGlossFallbackToLead: false,
        TableOfContentsMarkdown: "- Definition\n  - Axioms",
        ReferencedTermTitles: ["Set (mathematics)"],
        Areas: ["Algebra"],
        ScrapedAtUtc: DateTimeOffset.UtcNow);

    private static MathArea CreateSampleArea(string name) => new(
        Name: name,
        SourcePageTitle: "Mathematics",
        SectionAnchor: name,
        MainArticleTitle: name,
        WikipediaUrl: $"https://en.wikipedia.org/wiki/Mathematics#{name}",
        TopLevelDescription: "Top level description of " + name,
        BaseTerms: ["Group (mathematics)", "Ring (mathematics)"],
        ScrapedAtUtc: DateTimeOffset.UtcNow);

    private sealed class FailingReadStore : IMathDictionaryStore
    {
        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task UpsertTermAsync(MathTerm term, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathTerm?> GetTermAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathTerm>> GetAllTermsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountTermsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertAreaAsync(MathArea area, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathArea?> GetAreaAsync(string areaKey, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathArea>> GetAllAreasAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountAreasAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertPersonAsync(MathPerson person, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathPerson?> GetPersonAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathPerson>> GetAllPeopleAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountPeopleAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertPublicationAsync(MathPublication publication, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathPublication?> GetPublicationAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathPublication>> GetAllPublicationsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountPublicationsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertOtherTopicAsync(OtherMathTopic topic, CancellationToken ct = default) => Task.CompletedTask;
        public Task<OtherMathTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<OtherMathTopic>> GetAllOtherTopicsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountOtherTopicsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertIrrelevancyAsync(IrrelevantPage irrelevancy, CancellationToken ct = default) => Task.CompletedTask;
        public Task<bool> IsIrrelevantAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<IrrelevantPage>> GetAllIrrelevanciesAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountIrrelevanciesAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken ct = default) => Task.CompletedTask;
        public Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task ClearBookmarkAsync(CancellationToken ct = default) => Task.CompletedTask;
        public void Dispose() { }
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
