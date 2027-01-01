using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.InMemory;
using Serilog.Sinks.InMemory.Assertions;
using WikiMaths.ExternalRequiredAdapters.Logging;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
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
            await using var dual = new DualSqliteMathsDictionaryAdapter(db1, db2, Logger.None);
            await dual.InitializeAsync();

            var term = CreateSampleStructure("Group (mathematics)");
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

            await using var check1 = new SqliteMathsDictionaryStore(db1);
            await using var check2 = new SqliteMathsDictionaryStore(db2);

            var t1 = Assert.IsType<AxiomatisedStructure>(await check1.GetTermAsync("Group (mathematics)"));
            var t2 = Assert.IsType<AxiomatisedStructure>(await check2.GetTermAsync("Group (mathematics)"));
            Assert.Equal(DefinitionForm.FormalAndAxiomatised, t1.DefinitionForm);
            Assert.Equal(term.InformalDefinition, t1.InformalDefinition);
            Assert.Equal(term.FormalDefinition, t1.FormalDefinition);
            Assert.Equal(term.MarkdownDefinition, t2.MarkdownDefinition);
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
        Assert.Throws<ArgumentException>(() => new DualSqliteMathsDictionaryAdapter(samePath, samePath, Logger.None));
    }

    [Fact]
    public async Task DualSqliteAdapter_PrimaryReadFailure_FallsBackToSecondaryAndLogsWarningWithContext()
    {
        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        await using var healthySecondary = SqliteMathsDictionaryStore.CreateInMemory();
        await healthySecondary.InitializeAsync();
        await healthySecondary.UpsertTermAsync(CreateSampleStructure("Group (mathematics)"));

        var failingPrimary = new FailingReadStore();
        await using var dual = new DualSqliteMathsDictionaryAdapter(
            failingPrimary,
            healthySecondary,
            "/fake/primary/wikimaths.db",
            healthySecondary.Location,
            logger);

        var loaded = await dual.GetTermAsync("Group (mathematics)");

        Assert.NotNull(loaded);
        Assert.Equal("Group (mathematics)", loaded!.PageTitle);

        sink.Should()
            .HaveMessage("Primary SQLite database read failed; falling back to secondary database. Operation={Operation}, EntityKey={EntityKey}, PrimaryPath={PrimaryPath}, SecondaryPath={SecondaryPath}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Warning)
            .WithProperty("Operation").WithValue("GetTerm")
            .WithProperty("EntityKey").WithValue("Group (mathematics)");
    }

    [Fact]
    public async Task DualSqliteAdapter_MultipleDefinitions_RoundTripAndOverwriteWithoutDuplicates()
    {
        await using var primary = SqliteMathsDictionaryStore.CreateInMemory();
        await using var secondary = SqliteMathsDictionaryStore.CreateInMemory();
        await using var dual = new DualSqliteMathsDictionaryAdapter(primary, secondary, "mem1", "mem2", Logger.None);
        await dual.InitializeAsync();

        var initial = CreateSampleStructure("Group (mathematics)");
        await dual.UpsertTermAsync(initial);

        var loadedPrimary = await primary.GetTermAsync("Group (mathematics)");
        var loadedSecondary = await secondary.GetTermAsync("Group (mathematics)");
        Assert.NotNull(loadedPrimary);
        Assert.NotNull(loadedSecondary);
        Assert.Equal(2, loadedPrimary!.Definitions.Count);
        Assert.Equal(2, loadedSecondary!.Definitions.Count);
        Assert.Equal(DefinitionKind.Informal, loadedPrimary.Definitions[0].Kind);
        Assert.Equal(DefinitionKind.ByAxiomatisation, loadedPrimary.Definitions[1].Kind);
        Assert.Equal("Definition", loadedPrimary.Definitions[1].SourceSection);
        Assert.Equal(initial.Definitions[1].Axioms, loadedSecondary.Definitions[1].Axioms);

        // Overwrite with 3 definitions and verify old ordinals are cleanly replaced
        var updated = initial with
        {
            Definitions =
            [
                .. initial.Definitions,
                new MathsDefinition(
                    Kind: DefinitionKind.ByConstruction,
                    Label: "Cayley representation",
                    PlainText: "Every group is isomorphic to a subgroup of a symmetric group.",
                    MarkdownText: "Every group is isomorphic to a subgroup of a symmetric group.",
                    Axioms: [],
                    MarkdownAxioms: [],
                    SourceSection: "Construction")
            ]
        };

        await dual.UpsertTermAsync(updated);
        var allPrimary = await primary.GetAllTermsAsync();
        var reloaded = Assert.Single(allPrimary);
        Assert.Equal(3, reloaded.Definitions.Count);
        Assert.Equal(DefinitionKind.ByConstruction, reloaded.Definitions[2].Kind);
        Assert.Equal("Cayley representation", reloaded.Definitions[2].Label);
    }

    private static MathsTerm CreateSampleStructure(string title) => new AxiomatisedStructure(
        PageTitle: title,
        DisplayName: title,
        WikipediaUrl: MathsTerm.BuildWikipediaUrl(title),
        InformalDefinition: "An intuitive collection of symmetries.",
        MarkdownInformalDefinition: "An intuitive collection of [symmetries](https://en.wikipedia.org/wiki/Symmetry).",
        FormalDefinition: "A set equipped with an associative binary operation with identity and inverses.",
        MarkdownFormalDefinition: "A [set](https://en.wikipedia.org/wiki/Set_(mathematics)) equipped with a [binary operation](https://en.wikipedia.org/wiki/Binary_operation).",
        DefinitionForm: DefinitionForm.FormalAndAxiomatised,
        Axioms: ["Associativity: (a*b)*c = a*(b*c)"],
        MarkdownAxioms: ["[Associativity](https://en.wikipedia.org/wiki/Associative_property): (a*b)*c = a*(b*c)"],
        Operations: ["Binary operation"],
        MarkdownOperations: ["[Binary operation](https://en.wikipedia.org/wiki/Binary_operation)"],
        GlossOrLeadSection: "Short gloss.",
        IsGlossFallbackToLead: false,
        TableOfContentsMarkdown: "- Definition\n  - Axioms",
        ReferencedTermTitles: ["Set (mathematics)"],
        Areas: ["Algebra"],
        ScrapedAtUtc: DateTimeOffset.UtcNow)
    {
        Definitions =
        [
            new MathsDefinition(
                Kind: DefinitionKind.Informal,
                Label: "Informal definition",
                PlainText: "An intuitive collection of symmetries.",
                MarkdownText: "An intuitive collection of [symmetries](https://en.wikipedia.org/wiki/Symmetry).",
                Axioms: [],
                MarkdownAxioms: [],
                SourceSection: "Lead"),
            new MathsDefinition(
                Kind: DefinitionKind.ByAxiomatisation,
                Label: "Definition",
                PlainText: "A set equipped with an associative binary operation with identity and inverses.",
                MarkdownText: "A [set](https://en.wikipedia.org/wiki/Set_(mathematics)) equipped with a [binary operation](https://en.wikipedia.org/wiki/Binary_operation).",
                Axioms: ["Associativity: (a*b)*c = a*(b*c)"],
                MarkdownAxioms: ["[Associativity](https://en.wikipedia.org/wiki/Associative_property): (a*b)*c = a*(b*c)"],
                SourceSection: "Definition")
        ]
    };

    private static MathsArea CreateSampleArea(string name) => new(
        Name: name,
        SourcePageTitle: "Mathematics",
        SectionAnchor: name,
        MainArticleTitle: name,
        WikipediaUrl: $"https://en.wikipedia.org/wiki/Mathematics#{name}",
        TopLevelDescription: "Top level description of " + name,
        BaseTerms: ["Group (mathematics)", "Ring (mathematics)"],
        ScrapedAtUtc: DateTimeOffset.UtcNow);

    private sealed class FailingReadStore : IMathsDictionaryStore
    {
        public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task UpsertTermAsync(MathsTerm term, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathsTerm?> GetTermAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathsTerm>> GetAllTermsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountTermsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertAreaAsync(MathsArea area, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathsArea?> GetAreaAsync(string areaKey, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathsArea>> GetAllAreasAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountAreasAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertPersonAsync(MathsPerson person, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathsPerson?> GetPersonAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathsPerson>> GetAllPeopleAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountPeopleAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertPublicationAsync(MathsPublication publication, CancellationToken ct = default) => Task.CompletedTask;
        public Task<MathsPublication?> GetPublicationAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<MathsPublication>> GetAllPublicationsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<int> CountPublicationsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task UpsertOtherTopicAsync(OtherMathsTopic topic, CancellationToken ct = default) => Task.CompletedTask;
        public Task<OtherMathsTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken ct = default) => throw new IOException("Simulated disk read error");
        public Task<IReadOnlyList<OtherMathsTopic>> GetAllOtherTopicsAsync(CancellationToken ct = default) => throw new IOException("Simulated disk read error");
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
