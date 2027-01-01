using System.Net;
using System.Text;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.InMemory;
using Serilog.Sinks.InMemory.Assertions;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.ExternalRequiredAdapters.Extraction;
using WikiMaths.ExternalRequiredAdapters.Logging;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class PageContentExtractorTests
{
    private readonly FakeWikipediaAdapter _fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();

    [Fact]
    public async Task LocalLlmBlockSelectorExtractorAdapter_SelectsDomBlocksAndPreservesLatexAndWikiLinks()
    {
        var groupPage = _fixtures.GetRequiredFixture("Group (mathematics)");
        var blocks = WikipediaHtmlParser.ParseDocumentBlocks(groupPage);

        var leadIdx = blocks.First(b => b.SectionPath == "Lead" && b.Kind == WikipediaHtmlParser.BlockKind.Paragraph).BlockId;
        var formalIdx = blocks.First(b =>
            b.SectionPath.EndsWith("Definition", StringComparison.OrdinalIgnoreCase) &&
            b.Kind == WikipediaHtmlParser.BlockKind.Paragraph &&
            b.Items[0].PlainText.Contains("binary operation", StringComparison.OrdinalIgnoreCase)).BlockId;
        var axiomIdx = blocks.First(b =>
            b.SectionPath.EndsWith("Definition", StringComparison.OrdinalIgnoreCase) &&
            b.Kind is WikipediaHtmlParser.BlockKind.DefinitionList or WikipediaHtmlParser.BlockKind.OrderedList or WikipediaHtmlParser.BlockKind.UnorderedList &&
            b.Items.Any(i => i.PlainText.Contains("Associativity", StringComparison.OrdinalIgnoreCase))).BlockId;

        var llmPayload = $$$"""
            {"choices":[{"message":{"role":"assistant","content":"```json\n{\"informal_block_ids\":[{{{leadIdx}}}],\"formal_block_ids\":[{{{formalIdx}}},9999],\"axiom_block_ids\":[{{{axiomIdx}}}],\"operation_block_ids\":[{{{axiomIdx}}}]}\n```"}}]}
            """;

        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(llmPayload, Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler);
        using var adapter = new LocalLlmBlockSelectorExtractorAdapter(
            new ExtractorConfig { Provider = "LocalLlm", LocalLlmModel = "qwen2.5:7b" },
            http);

        var selection = await adapter.SelectTermBlocksAsync(groupPage, TermKind.AxiomatisedStructure, blocks);

        Assert.NotNull(selection);
        Assert.Equal([leadIdx], selection!.InformalBlockIds);
        // Out-of-range block ID 9999 must be dropped
        Assert.Equal([formalIdx], selection.FormalBlockIds);
        Assert.Equal([axiomIdx], selection.AxiomBlockIds);
        // Axiom block IDs must never duplicate into operation_block_ids
        Assert.Empty(selection.OperationBlockIds);

        var extractor = new MathsTermExtractor(new MathsTermClassifier());
        var term = extractor.ExtractFromSelection(groupPage, blocks, selection, ["Algebra"], kind: TermKind.AxiomatisedStructure);

        Assert.Equal(DefinitionForm.FormalAndAxiomatised, term.DefinitionForm);
        Assert.Contains("[binary operation](https://en.wikipedia.org/wiki/Binary_operation)", term.MarkdownFormalDefinition);
        Assert.Contains("$G$", term.MarkdownFormalDefinition);
        Assert.DoesNotContain("$", term.FormalDefinition);
        Assert.True(term.Axioms.Count >= 3);
        Assert.Empty(term.Operations);
    }

    [Fact]
    public async Task LocalLlmBlockSelectorExtractorAdapter_FilterPersonDomainLinks_DropsNonMathsAndRejectsHallucinations()
    {
        var wilesPage = _fixtures.GetRequiredFixture("Andrew Wiles");
        var candidates = new[]
        {
            "Fermat's Last Theorem",
            "Elliptic curve",
            "Maurice Frank Wiles",
            "Barry Mazur",
            "Modular form"
        };

        var llmPayload = """
            {"choices":[{"message":{"role":"assistant","content":"{\"related_maths_titles\":[\"Fermat's Last Theorem\",\"Elliptic curve\",\"Modular form\",\"Invented Hallucinated Theorem\"]}"}}]}
            """;

        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(llmPayload, Encoding.UTF8, "application/json")
        });

        using var http = new HttpClient(handler);
        using var adapter = new LocalLlmBlockSelectorExtractorAdapter(
            new ExtractorConfig { Provider = "LocalLlm", LocalLlmModel = "qwen2.5:7b" },
            http);

        var filtered = await adapter.FilterPersonDomainLinksAsync(wilesPage, candidates);

        Assert.NotNull(filtered);
        Assert.Equal(["Fermat's Last Theorem", "Elliptic curve", "Modular form"], filtered!);
        Assert.DoesNotContain("Maurice Frank Wiles", filtered!);
        Assert.DoesNotContain("Invented Hallucinated Theorem", filtered!);
    }

    [Fact]
    public async Task FallbackPageContentExtractorAdapter_LogsWarningAndReturnsNullWhenPrimaryThrows()
    {
        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        using var fallback = new FallbackPageContentExtractorAdapter(new ThrowingExtractor(), logger);
        var page = _fixtures.GetRequiredFixture("Group (mathematics)");
        var blocks = WikipediaHtmlParser.ParseDocumentBlocks(page);

        var selection = await fallback.SelectTermBlocksAsync(page, TermKind.AxiomatisedStructure, blocks);
        Assert.Null(selection);

        var links = await fallback.FilterPersonDomainLinksAsync(_fixtures.GetRequiredFixture("Andrew Wiles"), ["Fermat's Last Theorem"]);
        Assert.Null(links);

        sink.Should()
            .HaveMessage("Primary content extractor failed; falling back to deterministic extractor. PageTitle={PageTitle}, PrimaryType={PrimaryType}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Warning);
        sink.Should()
            .HaveMessage("Primary person-link filter failed; falling back to deterministic filter. PageTitle={PageTitle}, PrimaryType={PrimaryType}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Warning);
    }

    [Fact]
    public async Task DictionaryBuilderRole_UsesContentExtractorForTermsAndPersonLinks()
    {
        var wiki = FakeWikipediaAdapter.LoadAllRealFixtures();
        await using var store = new InMemorySqliteDictionaryAdapter();
        var classifier = new MathsTermClassifier();
        var pageClassifier = new HeuristicPageClassifierAdapter(classifier);

        var fakeExtractor = new FakePageContentExtractor();
        var assocPage = wiki.GetRequiredFixture("Associative property");
        var assocBlocks = WikipediaHtmlParser.ParseDocumentBlocks(assocPage);
        var defParaId = assocBlocks.First(b =>
            b.SectionPath == "Definition" &&
            b.Kind == WikipediaHtmlParser.BlockKind.Paragraph).BlockId;
        var defFormulaId = assocBlocks.First(b =>
            b.SectionPath == "Definition" &&
            b.Kind == WikipediaHtmlParser.BlockKind.DefinitionList).BlockId;

        fakeExtractor.SetSelection(
            "Associative property",
            new PageContentSelection([0], [defParaId, defFormulaId], [], [], "FakeExtractor"));
        fakeExtractor.SetPersonLinks(
            "Andrew Wiles",
            ["Fermat's Last Theorem", "Modularity theorem", "Elliptic curve"]);

        var builder = new DictionaryBuilderRole(
            wiki,
            store,
            new RecordingRateLimiter(),
            new CapturingProgressObserver(),
            pageClassifier,
            new MathsAreaExtractor(classifier),
            new MathsTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            Logger.None,
            fakeExtractor);

        await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds:
            [
                new SeedPageFragment("Associative property", null, SeedKind.Term),
                new SeedPageFragment("Andrew Wiles", null, SeedKind.Term)
            ],
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 5,
            MaxDepth: 0));

        var assoc = await store.GetTermAsync("Associative property");
        Assert.NotNull(assoc);
        Assert.Contains("(x ∗ y) ∗ z = x ∗ (y ∗ z)", assoc!.FormalDefinition);
        Assert.Contains(@"\ast", assoc.MarkdownFormalDefinition);

        var wiles = await store.GetPersonAsync("Andrew Wiles");
        Assert.NotNull(wiles);
        Assert.Equal(["Fermat's Last Theorem", "Modularity theorem", "Elliptic curve"], wiles!.RelatedDomainTitles);
        Assert.DoesNotContain("Maurice Frank Wiles", wiles.RelatedDomainTitles);
    }

    private sealed class ThrowingExtractor : IPageContentExtractor
    {
        public Task<PageContentSelection?> SelectTermBlocksAsync(
            WikipediaPageContent page,
            TermKind kind,
            IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
            CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Simulated offline local LLM");

        public Task<IReadOnlyList<string>?> FilterPersonDomainLinksAsync(
            WikipediaPageContent page,
            IReadOnlyList<string> candidateTitles,
            CancellationToken cancellationToken = default) =>
            throw new HttpRequestException("Simulated offline local LLM");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
