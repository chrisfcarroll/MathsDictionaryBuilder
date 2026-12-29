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
    private readonly HeuristicPageClassifierAdapter _heuristic = new(new MathTermClassifier());

    [Theory]
    [InlineData("Group (mathematics)", PageKind.MathObject)]
    [InlineData("Vector space", PageKind.MathObject)]
    [InlineData("Ring (mathematics)", PageKind.MathObject)]
    [InlineData("Field (mathematics)", PageKind.MathObject)]
    [InlineData("Prime number", PageKind.MathObject)]
    [InlineData("Set (mathematics)", PageKind.MathObject)]
    [InlineData("Binary operation", PageKind.MathOperation)]
    [InlineData("Associative property", PageKind.MathProperty)]
    [InlineData("Equivalence relation", PageKind.MathRelationship)]
    [InlineData("Fermat's Last Theorem", PageKind.MathTheorem)]
    [InlineData("Number theory", PageKind.Area)]
    [InlineData("Andrew Wiles", PageKind.Person)]
    [InlineData("Euclid's Elements", PageKind.Publication)]
    [InlineData("Babylonian mathematics", PageKind.OtherTopic)]
    [InlineData("Alexandria", PageKind.Irrelevancy)]
    public async Task HeuristicClassifier_RealWikipediaFixtures_ClassifiesAllTenTaxonomyClasses(
        string pageTitle,
        PageKind expectedKind)
    {
        var page = _fixtures.GetRequiredFixture(pageTitle);

        var result = await _heuristic.ClassifyAsync(page);

        Assert.Equal(expectedKind, result.Kind);
        Assert.True(result.Confidence >= 0.8);
    }

    [Fact]
    public async Task HeuristicClassifier_IntegerWithSingleIntegersCategory_ClassifiesAsMathObject()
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

        Assert.Equal(PageKind.MathObject, result.Kind);
    }

    [Fact]
    public void DomainEntityExtractor_AndrewWilesRealFixture_CapturesRelatedMathematicalDomainObjects()
    {
        var extractor = new DomainEntityExtractor(new MathTermClassifier());
        var page = _fixtures.GetRequiredFixture("Andrew Wiles");

        var person = extractor.ExtractPerson(page);

        Assert.Equal("Andrew Wiles", person.Name);
        Assert.False(string.IsNullOrWhiteSpace(person.Summary));
        Assert.Contains(person.RelatedDomainTitles, t => t.Contains("Fermat's Last Theorem", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(person.RelatedDomainTitles, t => t.Contains("Number theory", StringComparison.OrdinalIgnoreCase) || t.Contains("Elliptic curve", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task DictionaryBuilder_RoutesAllTaxonomyClassesAndHaltsOnIrrelevancyAndOtherTopic()
    {
        var wiki = FakeWikipediaAdapter.LoadAllRealFixtures();
        await using var store = new InMemorySqliteDictionaryAdapter();
        var classifier = new MathTermClassifier();
        var pageClassifier = new HeuristicPageClassifierAdapter(classifier);

        var builder = new DictionaryBuilderRole(
            wiki,
            store,
            new RecordingRateLimiter(),
            new CapturingProgressObserver(),
            pageClassifier,
            new MathAreaExtractor(classifier),
            new MathTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            Logger.None);

        var seeds = new[]
        {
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
            MaxTerms: 20,
            MaxDepth: 0,
            RecurseIntoOtherTopics: false));

        // 5 distinct MathTerm subclasses persisted & rehydrated with exact runtime types
        Assert.IsType<MathObject>(await store.GetTermAsync("Group (mathematics)"));
        Assert.IsType<MathOperation>(await store.GetTermAsync("Binary operation"));
        Assert.IsType<MathProperty>(await store.GetTermAsync("Associative property"));
        Assert.IsType<MathRelationship>(await store.GetTermAsync("Equivalence relation"));
        Assert.IsType<MathTheorem>(await store.GetTermAsync("Fermat's Last Theorem"));

        // Area routed to math_areas, NOT math_terms
        Assert.Null(await store.GetTermAsync("Number theory"));
        Assert.NotNull(await store.GetAreaAsync("Number theory#"));

        // Person + related domain objects persisted to BOTH SQLite DBs
        var wiles = await store.SecondaryStore.GetPersonAsync("Andrew Wiles");
        Assert.NotNull(wiles);
        Assert.Contains(wiles!.RelatedDomainTitles, t => t.Contains("Fermat's Last Theorem", StringComparison.OrdinalIgnoreCase));

        // Publication & OtherTopic persisted
        Assert.NotNull(await store.GetPublicationAsync("Euclid's Elements"));
        Assert.NotNull(await store.GetOtherTopicAsync("Babylonian mathematics"));

        // Irrelevancy recorded in irrelevancies table & NEVER retrieved again even after ResetBookmark
        Assert.True(await store.IsIrrelevantAsync("Alexandria"));
        Assert.Null(await store.GetTermAsync("Alexandria"));

        var fetchesBefore = wiki.FetchedTitles.Count(t => t.Equals("Alexandria", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, fetchesBefore);

        // Re-run with ResetBookmark=true seeded with Alexandria -> must NOT call Wikipedia for Alexandria again
        await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds: [new SeedPageFragment("Alexandria", null, SeedKind.Term)],
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 5,
            MaxDepth: 0,
            ResetBookmark: true));

        var fetchesAfter = wiki.FetchedTitles.Count(t => t.Equals("Alexandria", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(1, fetchesAfter);
        Assert.True(await store.IsIrrelevantAsync("Alexandria"));
        Assert.Equal(1, summary.PeopleCovered);
        Assert.Equal(1, summary.PublicationsCovered);
        Assert.Equal(1, summary.OtherTopicsCovered);
    }

    [Fact]
    public async Task DictionaryBuilder_OtherTopicRecursion_RespectsConfigToggle()
    {
        var wiki = new FakeWikipediaAdapter();
        wiki.AddPage(new WikipediaPageContent(
            1,
            "Babylonian mathematics",
            "Babylonian mathematics",
            MathTerm.BuildWikipediaUrl("Babylonian mathematics"),
            """<p>Babylonian mathematics is the mathematics developed by Mesopotamian scribes, including early <a href="/wiki/Quadratic_equation" title="Quadratic equation">quadratic equations</a>.</p>""",
            [],
            ["Babylonian_mathematics", "History_of_mathematics"],
            ["Quadratic equation"]));
        wiki.AddPage(new WikipediaPageContent(
            2,
            "Quadratic equation",
            "Quadratic equation",
            MathTerm.BuildWikipediaUrl("Quadratic equation"),
            """<p>In algebra, a quadratic equation is an equation of degree two.</p>""",
            [],
            ["Equations", "Elementary_algebra"],
            []));

        var classifier = new MathTermClassifier();
        var pageClassifier = new HeuristicPageClassifierAdapter(classifier);

        // Case 1: RecurseIntoOtherTopics = false -> halts at Babylonian mathematics, does NOT fetch Quadratic equation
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
                pageClassifier, new MathAreaExtractor(classifier), new MathTermExtractor(classifier),
                new DomainEntityExtractor(classifier), Logger.None);

            await builder1.BuildAsync(new DictionaryBuildOptions(
                [], new WikipediaCredentials(null, null), MaxTerms: 10, MaxDepth: 2, RecurseIntoOtherTopics: false));

            Assert.NotNull(await store1.GetOtherTopicAsync("Babylonian mathematics"));
            Assert.Null(await store1.GetTermAsync("Quadratic equation"));
        }

        // Case 2: RecurseIntoOtherTopics = true -> continues recursion to Quadratic equation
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
                pageClassifier, new MathAreaExtractor(classifier), new MathTermExtractor(classifier),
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
                """{"choices":[{"message":{"role":"assistant","content":"```json\n{\"kind\":\"MathTheorem\",\"confidence\":0.97,\"reason\":\"Named mathematical theorem\"}\n```"}}]}""",
                Encoding.UTF8,
                "application/json")
        });

        using var http = new HttpClient(handler);
        using var adapter = new LocalLlmHttpPageClassifierAdapter(
            new ClassifierConfig { LocalLlmEndpoint = "http://localhost:11434/v1/chat/completions", LocalLlmModel = "qwen2.5:7b" },
            http);

        var page = _fixtures.GetRequiredFixture("Fermat's Last Theorem");
        var result = await adapter.ClassifyAsync(page);

        Assert.Equal(PageKind.MathTheorem, result.Kind);
        Assert.Equal(0.97, result.Confidence, 2);
        Assert.Contains("qwen2.5:7b", result.ClassifierName);
    }

    [Fact]
    public void OnnxGliClassHelpers_FormatPromptSigmoidAndTokenizeSpecialTokens()
    {
        var prompt = OnnxGliClassPageClassifierAdapter.FormatUniEncoderPrompt(
            "Title: Group",
            ["object", "theorem"],
            promptFirst: true);
        Assert.Equal("<<LABEL>>object<<LABEL>>theorem<<SEP>>Title: Group", prompt);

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
                "vocab": {"[UNK]": 0, "[CLS]": 1, "[SEP]": 2, "object": 20, "theorem": 21, "Group": 22},
                "merges": []
              }
            }
            """;

        var tok = HuggingFaceBpeTokenizer.LoadFromJson(miniTokenizerJson);
        var ids = tok.Encode("<<LABEL>>object<<LABEL>>theorem<<SEP>>Group", maxTokens: 32);

        Assert.Equal(1, ids[0]);       // [CLS]
        Assert.Contains(10L, ids);     // <<LABEL>>
        Assert.Contains(11L, ids);     // <<SEP>>
        Assert.Contains(20L, ids);     // object
        Assert.Contains(21L, ids);     // theorem
        Assert.Equal(2, ids[^1]);      // [SEP]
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

        Assert.Equal(PageKind.MathObject, result.Kind);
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
