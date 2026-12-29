using System.Net;
using System.Text;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Sinks.InMemory;
using Serilog.Sinks.InMemory.Assertions;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.ExternalRequiredAdapters.Logging;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class PageClassificationTests
{
    private readonly FakeWikipediaAdapter _fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();
    private readonly HeuristicPageClassifierAdapter _heuristic = new(new MathsTermClassifier());

    [Theory]
    [InlineData("Number", PageKind.InformalMathsObject)]
    [InlineData("Prime number", PageKind.DefinedMathsObject)]
    [InlineData("Set (mathematics)", PageKind.AxiomatisedStructure)]
    [InlineData("Group (mathematics)", PageKind.AxiomatisedStructure)]
    [InlineData("Vector space", PageKind.AxiomatisedStructure)]
    [InlineData("Ring (mathematics)", PageKind.AxiomatisedStructure)]
    [InlineData("Field (mathematics)", PageKind.AxiomatisedStructure)]
    [InlineData("Metric space", PageKind.AxiomatisedStructure)]
    [InlineData("Euclidean space", PageKind.AxiomatisedStructure)]
    [InlineData("Natural number", PageKind.AxiomatisedStructure)]
    [InlineData("Real number", PageKind.AxiomatisedStructure)]
    [InlineData("Peano axioms", PageKind.AxiomatisedStructure)]
    [InlineData("Binary operation", PageKind.MathsOperation)]
    [InlineData("Associative property", PageKind.MathsProperty)]
    [InlineData("Equivalence relation", PageKind.MathsRelationship)]
    [InlineData("Implicit function", PageKind.MathsRelationship)]
    [InlineData("Fermat's Last Theorem", PageKind.MathsTheorem)]
    [InlineData("Number theory", PageKind.Area)]
    [InlineData("Andrew Wiles", PageKind.Person)]
    [InlineData("Euclid's Elements", PageKind.Publication)]
    [InlineData("Babylonian mathematics", PageKind.OtherTopic)]
    [InlineData("Alexandria", PageKind.Irrelevancy)]
    public async Task HeuristicClassifier_RealWikipediaFixtures_ClassifiesAllTwelveTaxonomyClasses(
        string pageTitle,
        PageKind expectedKind)
    {
        var page = _fixtures.GetRequiredFixture(pageTitle);

        var result = await _heuristic.ClassifyAsync(page);

        Assert.Equal(expectedKind, result.Kind);
        Assert.True(result.Confidence >= 0.8);
    }

    [Fact]
    public async Task HeuristicClassifier_IntegerWithSingleIntegersCategory_ClassifiesAsAxiomatisedStructure()
    {
        var integerPage = new WikipediaPageContent(
            PageId: 15270,
            Title: "Integer",
            DisplayTitle: "Integer",
            CanonicalUrl: "https://en.wikipedia.org/wiki/Integer",
            HtmlContent: """<div class="shortdescription">Number in {..., −2, −1, 0, 1, 2, ...}</div><p>An integer is the number zero (0), a positive natural number (1, 2, 3, ...), or the negation of a positive natural number.</p>""",
            Sections: [],
            Categories: ["Integers"],
            InternalLinks: ["Natural number"]);

        var result = await _heuristic.ClassifyAsync(integerPage);

        Assert.Equal(PageKind.AxiomatisedStructure, result.Kind);
    }

    [Theory]
    [InlineData("InformalMathsObject", PageKind.InformalMathsObject)]
    [InlineData("InformalMathObject", PageKind.InformalMathsObject)]
    [InlineData("DefinedMathsObject", PageKind.DefinedMathsObject)]
    [InlineData("MathObject", PageKind.DefinedMathsObject)]
    [InlineData("AxiomatisedStructure", PageKind.AxiomatisedStructure)]
    [InlineData("AxiomatizedStructure", PageKind.AxiomatisedStructure)]
    [InlineData("MathsStructure", PageKind.AxiomatisedStructure)]
    [InlineData("MathStructure", PageKind.AxiomatisedStructure)]
    [InlineData("AxiomSystem", PageKind.AxiomatisedStructure)]
    [InlineData("MathsTheorem", PageKind.MathsTheorem)]
    [InlineData("MathTheorem", PageKind.MathsTheorem)]
    public void PageFeatureBuilder_TryParsePageKind_AcceptsBothBritishAndAmericanSpellings(string input, PageKind expected)
    {
        Assert.True(PageFeatureBuilder.TryParsePageKind(input, out var parsed));
        Assert.Equal(expected, parsed);
    }

    [Fact]
    public void DomainEntityExtractor_AndrewWilesRealFixture_FiltersNonDomainNoiseAndKeepsMathLinks()
    {
        var extractor = new DomainEntityExtractor(new MathsTermClassifier());
        var page = _fixtures.GetRequiredFixture("Andrew Wiles");

        var person = extractor.ExtractPerson(page);

        Assert.Equal("Andrew Wiles", person.Name);
        Assert.False(string.IsNullOrWhiteSpace(person.Summary));
        Assert.Contains(person.RelatedDomainTitles, t => t.Contains("Fermat's Last Theorem", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(person.RelatedDomainTitles, t => t.Contains("Number theory", StringComparison.OrdinalIgnoreCase) || t.Contains("Elliptic curve", StringComparison.OrdinalIgnoreCase));

        // Institutions, awards, and honours must NOT pollute person_relations
        Assert.DoesNotContain("Royal Society", person.RelatedDomainTitles);
        Assert.DoesNotContain("University of Oxford", person.RelatedDomainTitles);
        Assert.DoesNotContain("Abel Prize", person.RelatedDomainTitles);
        Assert.DoesNotContain("Copley Medal", person.RelatedDomainTitles);
    }

    [Fact]
    public async Task DictionaryBuilder_RoutesAllTaxonomyClassesAndCoalescesAreas()
    {
        var wiki = FakeWikipediaAdapter.LoadAllRealFixtures();
        await using var store = new InMemorySqliteDictionaryAdapter();
        var classifier = new MathsTermClassifier();
        var pageClassifier = new HeuristicPageClassifierAdapter(classifier);

        var builder = new DictionaryBuilderRole(
            wiki,
            store,
            new RecordingRateLimiter(),
            new CapturingProgressObserver(),
            pageClassifier,
            new MathsAreaExtractor(classifier),
            new MathsTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            Logger.None);

        var seeds = new[]
        {
            SeedPageFragment.DefaultAreasOfMathematics,
            new SeedPageFragment("Number", null, SeedKind.Term),
            new SeedPageFragment("Prime number", null, SeedKind.Term),
            new SeedPageFragment("Group (mathematics)", null, SeedKind.Term),
            new SeedPageFragment("Binary operation", null, SeedKind.Term),
            new SeedPageFragment("Associative property", null, SeedKind.Term),
            new SeedPageFragment("Equivalence relation", null, SeedKind.Term),
            new SeedPageFragment("Fermat's Last Theorem", null, SeedKind.Term),
            new SeedPageFragment("Number theory", null, SeedKind.Term),
            new SeedPageFragment("Andrew Wiles", null, SeedKind.Term),
            new SeedPageFragment("Euclid's Elements", null, SeedKind.Term),
            new SeedPageFragment("Babylonian mathematics", null, SeedKind.Term),
            new SeedPageFragment("Alexandria", null, SeedKind.Term)
        };

        var summary = await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds: seeds,
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 30,
            MaxDepth: 0,
            RecurseIntoOtherTopics: false));

        var number = Assert.IsType<InformalMathsObject>(await store.GetTermAsync("Number"));
        Assert.Equal(DefinitionForm.InformalOnly, number.DefinitionForm);
        Assert.Empty(number.FormalDefinition);
        Assert.False(string.IsNullOrWhiteSpace(number.InformalDefinition));

        var prime = Assert.IsType<DefinedMathsObject>(await store.GetTermAsync("Prime number"));
        Assert.Equal(DefinitionForm.Formal, prime.DefinitionForm);
        Assert.False(string.IsNullOrWhiteSpace(prime.FormalDefinition));

        var group = Assert.IsType<AxiomatisedStructure>(await store.GetTermAsync("Group (mathematics)"));
        Assert.Equal(DefinitionForm.FormalAndAxiomatised, group.DefinitionForm);
        Assert.NotEmpty(group.Axioms);

        Assert.IsType<MathsOperation>(await store.GetTermAsync("Binary operation"));
        Assert.IsType<MathsProperty>(await store.GetTermAsync("Associative property"));
        Assert.IsType<MathsRelationship>(await store.GetTermAsync("Equivalence relation"));
        Assert.IsType<MathsTheorem>(await store.GetTermAsync("Fermat's Last Theorem"));

        // Area from Mathematics#Number_theory and Number theory article coalesce into ONE canonical row
        Assert.Null(await store.GetTermAsync("Number theory"));
        var allAreas = await store.GetAllAreasAsync();
        Assert.Single(allAreas, a => a.Name.Equals("Number theory", StringComparison.OrdinalIgnoreCase));

        var wiles = await store.SecondaryStore.GetPersonAsync("Andrew Wiles");
        Assert.NotNull(wiles);
        Assert.Contains(wiles!.RelatedDomainTitles, t => t.Contains("Fermat's Last Theorem", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain("Alexandria", wiles.RelatedDomainTitles);

        Assert.NotNull(await store.GetPublicationAsync("Euclid's Elements"));
        Assert.NotNull(await store.GetOtherTopicAsync("Babylonian mathematics"));

        Assert.True(await store.IsIrrelevantAsync("Alexandria"));
        Assert.Null(await store.GetTermAsync("Alexandria"));
        Assert.Equal(1, wiki.FetchedTitles.Count(t => t.Equals("Alexandria", StringComparison.OrdinalIgnoreCase)));

        await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds: [new SeedPageFragment("Alexandria", null, SeedKind.Term)],
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 5,
            MaxDepth: 0,
            ResetBookmark: true));

        Assert.Equal(1, wiki.FetchedTitles.Count(t => t.Equals("Alexandria", StringComparison.OrdinalIgnoreCase)));
        Assert.True(summary.PeopleCovered >= 1);
        Assert.True(summary.PublicationsCovered >= 1);
        Assert.True(summary.OtherTopicsCovered >= 1);
    }

    [Fact]
    public async Task DictionaryBuilder_OtherTopicRecursion_RespectsConfigToggle()
    {
        var wiki = new FakeWikipediaAdapter();
        wiki.AddPage(new WikipediaPageContent(
            1,
            "Babylonian mathematics",
            "Babylonian mathematics",
            MathsTerm.BuildWikipediaUrl("Babylonian mathematics"),
            """<p>Babylonian mathematics is the mathematics developed by Mesopotamian scribes, including early <a href="/wiki/Quadratic_equation" title="Quadratic equation">quadratic equations</a>.</p>""",
            [],
            ["Babylonian_mathematics", "History_of_mathematics"],
            ["Quadratic equation"]));
        wiki.AddPage(new WikipediaPageContent(
            2,
            "Quadratic equation",
            "Quadratic equation",
            MathsTerm.BuildWikipediaUrl("Quadratic equation"),
            """<p>In algebra, a quadratic equation is a polynomial equation of degree two.</p>""",
            [],
            ["Equations", "Elementary_algebra"],
            []));

        var classifier = new MathsTermClassifier();
        var pageClassifier = new HeuristicPageClassifierAdapter(classifier);

        await using (var store1 = new InMemorySqliteDictionaryAdapter())
        {
            await store1.InitializeAsync();
            await store1.SaveBookmarkAsync(new CrawlBookmark
            {
                IsInitialized = true,
                PendingTerms = [new TermWorkItem("Babylonian mathematics", "History", 0)]
            });

            var builder1 = new DictionaryBuilderRole(
                wiki, store1, new RecordingRateLimiter(), new CapturingProgressObserver(),
                pageClassifier, new MathsAreaExtractor(classifier), new MathsTermExtractor(classifier),
                new DomainEntityExtractor(classifier), Logger.None);

            await builder1.BuildAsync(new DictionaryBuildOptions(
                [], new WikipediaCredentials(null, null), MaxTerms: 10, MaxDepth: 2, RecurseIntoOtherTopics: false));

            Assert.NotNull(await store1.GetOtherTopicAsync("Babylonian mathematics"));
            Assert.Null(await store1.GetTermAsync("Quadratic equation"));
        }

        await using (var store2 = new InMemorySqliteDictionaryAdapter())
        {
            await store2.InitializeAsync();
            await store2.SaveBookmarkAsync(new CrawlBookmark
            {
                IsInitialized = true,
                PendingTerms = [new TermWorkItem("Babylonian mathematics", "History", 0)]
            });

            var builder2 = new DictionaryBuilderRole(
                wiki, store2, new RecordingRateLimiter(), new CapturingProgressObserver(),
                pageClassifier, new MathsAreaExtractor(classifier), new MathsTermExtractor(classifier),
                new DomainEntityExtractor(classifier), Logger.None);

            await builder2.BuildAsync(new DictionaryBuildOptions(
                [], new WikipediaCredentials(null, null), MaxTerms: 10, MaxDepth: 2, RecurseIntoOtherTopics: true));

            Assert.NotNull(await store2.GetOtherTopicAsync("Babylonian mathematics"));
            Assert.NotNull(await store2.GetTermAsync("Quadratic equation"));
        }
    }

    [Fact]
    public async Task LocalLlmHttpPageClassifierAdapter_ParsesOpenAiCompatibleResponse()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"choices":[{"message":{"role":"assistant","content":"```json\n{\"kind\":\"MathsTheorem\",\"confidence\":0.97,\"reason\":\"Named mathematical theorem\"}\n```"}}]}""",
                Encoding.UTF8,
                "application/json")
        });

        using var http = new HttpClient(handler);
        using var adapter = new LocalLlmHttpPageClassifierAdapter(
            new ClassifierConfig { LocalLlmEndpoint = "http://localhost:11434/v1/chat/completions", LocalLlmModel = "qwen2.5:7b" },
            http);

        var page = _fixtures.GetRequiredFixture("Fermat's Last Theorem");
        var result = await adapter.ClassifyAsync(page);

        Assert.Equal(PageKind.MathsTheorem, result.Kind);
        Assert.Equal(0.97, result.Confidence, 2);
        Assert.Contains("qwen2.5:7b", result.ClassifierName);
    }

    [Fact]
    public void OnnxGliClassHelpers_FormatPromptSigmoidAndTokenizeSpecialTokens()
    {
        var prompt = OnnxGliClassPageClassifierAdapter.FormatUniEncoderPrompt(
            "Title: Group",
            ["structure", "theorem"],
            promptFirst: true);
        Assert.Equal("<<LABEL>>structure<<LABEL>>theorem<<SEP>>Title: Group", prompt);

        var probs = OnnxGliClassPageClassifierAdapter.Sigmoid([0f, 4f, -4f]);
        Assert.Equal(0.5, probs[0], 3);
        Assert.True(probs[1] > 0.98);
        Assert.True(probs[2] < 0.02);

        var miniTokenizerJson = """
            {
              "added_tokens": [
                {"id": 1, "content": "[CLS]", "special": true},
                {"id": 2, "content": "[SEP]", "special": true},
                {"id": 10, "content": "<<LABEL>>", "special": true},
                {"id": 11, "content": "<<SEP>>", "special": true}
              ],
              "pre_tokenizer": {"type": "ByteLevel"},
              "model": {
                "vocab": {"[UNK]": 0, "[CLS]": 1, "[SEP]": 2, "structure": 20, "theorem": 21, "Group": 22},
                "merges": []
              }
            }
            """;

        var tok = HuggingFaceBpeTokenizer.LoadFromJson(miniTokenizerJson);
        var ids = tok.Encode("<<LABEL>>structure<<LABEL>>theorem<<SEP>>Group", maxTokens: 32);

        Assert.Equal(1, ids[0]);
        Assert.Contains(10L, ids);
        Assert.Contains(11L, ids);
        Assert.Contains(20L, ids);
        Assert.Contains(21L, ids);
        Assert.Equal(2, ids[^1]);
    }

    [Fact]
    public async Task FallbackPageClassifierAdapter_FallsBackAndLogsWarningWhenPrimaryThrows()
    {
        var sink = new InMemorySink();
        using var logger = SerilogConfigurationFactory
            .CreateBaseConfiguration(LogEventLevel.Warning)
            .WriteTo.Sink(sink)
            .CreateLogger();

        using var fallbackAdapter = new FallbackPageClassifierAdapter(
            new ThrowingClassifier(),
            _heuristic,
            minConfidence: 0.4,
            logger);

        var result = await fallbackAdapter.ClassifyAsync(_fixtures.GetRequiredFixture("Group (mathematics)"));

        Assert.Equal(PageKind.AxiomatisedStructure, result.Kind);
        sink.Should()
            .HaveMessage("Primary classifier failed; falling back to heuristic classifier. PageTitle={PageTitle}, PrimaryType={PrimaryType}")
            .Appearing().Once()
            .WithLevel(LogEventLevel.Warning);
    }

    private sealed class ThrowingClassifier : IPageClassifier
    {
        public Task<PageClassification> ClassifyAsync(WikipediaPageContent page, CancellationToken ct = default) =>
            throw new DllNotFoundException("Simulated missing native ONNX library");
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(responder(request));
    }
}
