using Serilog.Core;
using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.ExternalRequiredAdapters.Wikidata;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Models;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class WikidataOntologyTests
{
    [Fact]
    public void WikipediaApiAdapter_ParseMediaWikiJson_ExtractsWikibaseItemAndShortDescription()
    {
        var json = """
            {
              "parse": {
                "title": "Group (mathematics)",
                "pageid": 19447,
                "displaytitle": "Group (mathematics)",
                "text": "<p>A group is a set equipped with an associative binary operation.</p>",
                "sections": [],
                "categories": [{"category": "Group_theory", "hidden": false}],
                "links": [],
                "properties": {
                  "wikibase_item": "Q83478",
                  "wikibase-shortdesc": "Set with associative invertible operation"
                }
              }
            }
            """;

        var page = WikipediaApiAdapter.ParseMediaWikiJson(json, "Group (mathematics)");

        Assert.NotNull(page);
        Assert.Equal("Q83478", page!.WikidataQid);
        Assert.Equal("Set with associative invertible operation", page.ShortDescription);
    }

    [Fact]
    public void WikidataOntologyAdapter_ParsesP31P279P106ByQidAndEnwikiTitle()
    {
        var json = """
            {
              "entities": {
                "Q184433": {
                  "id": "Q184433",
                  "sitelinks": { "enwiki": { "title": "Andrew Wiles" } },
                  "claims": {
                    "P31": [{ "mainsnak": { "datavalue": { "value": { "id": "Q5" } } } }],
                    "P106": [{ "mainsnak": { "datavalue": { "value": { "id": "Q170790" } } } }]
                  }
                },
                "Q12479": {
                  "id": "Q12479",
                  "sitelinks": { "enwiki": { "title": "Number theory" } },
                  "claims": {
                    "P31": [{ "mainsnak": { "datavalue": { "value": { "id": "Q1936384" } } } }],
                    "P279": [{ "mainsnak": { "datavalue": { "value": { "id": "Q395" } } } }]
                  }
                }
              }
            }
            """;

        var byQid = WikidataOntologyAdapter.ParseEntitiesByQid(json);
        Assert.True(byQid["Q184433"].IsHuman);
        Assert.True(byQid["Q184433"].HasMathematicalOccupation);
        Assert.True(byQid["Q12479"].IsBranchOfMathematics);
        Assert.Contains("Q395", byQid["Q12479"].SubclassOfQids);

        var byTitle = WikidataOntologyAdapter.ParseEntitiesByEnwikiTitle(json);
        Assert.True(byTitle["Andrew Wiles"].IsNonDomainPersonRelationTarget);
        Assert.False(byTitle["Number theory"].IsNonDomainPersonRelationTarget);
    }

    [Fact]
    public async Task HeuristicClassifier_UsesWikidataOntologyForAmbiguousPages()
    {
        var classifier = new HeuristicPageClassifierAdapter(new MathsTermClassifier());

        var humanNonMaths = new WikipediaPageContent(
            1, "Some Person", "Some Person", MathsTerm.BuildWikipediaUrl("Some Person"),
            "<p>A notable figure.</p>", [], ["Mathematics"], [],
            WikidataQid: "Q999001",
            WikidataOntology: new WikidataEntityOntology("Q999001", [WikidataQids.Human], [], []));

        var nonMathsResult = await classifier.ClassifyAsync(humanNonMaths);
        Assert.Equal(PageKind.Irrelevancy, nonMathsResult.Kind);
        Assert.Equal("Heuristic+Wikidata", nonMathsResult.ClassifierName);

        var proofTool = new WikipediaPageContent(
            2, "Lean (proof assistant)", "Lean", MathsTerm.BuildWikipediaUrl("Lean (proof assistant)"),
            "<p>In mathematics and computer science, Lean is an interactive theorem prover.</p>", [], ["Proof_assistants"], [],
            WikidataQid: "Q999002",
            WikidataOntology: new WikidataEntityOntology("Q999002", [WikidataQids.Software], [], []));

        var toolResult = await classifier.ClassifyAsync(proofTool);
        Assert.Equal(PageKind.OtherTopic, toolResult.Kind);
    }

    [Fact]
    public async Task DictionaryBuilder_WithWikidataGateway_PersistsQidAndFiltersPersonRelationsByP31()
    {
        var wiki = new FakeWikipediaAdapter();
        var wikidata = new FakeWikidataOntologyGateway();

        wiki.AddPage(new WikipediaPageContent(
            PageId: 8001,
            Title: "Andrew Wiles",
            DisplayTitle: "Andrew Wiles",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Andrew Wiles"),
            HtmlContent: """
                <div class="mw-parser-output">
                  <p>Sir Andrew Wiles is a mathematician who proved <a href="/wiki/Fermat%27s_Last_Theorem" title="Fermat's Last Theorem">Fermat's Last Theorem</a>, collaborating with <a href="/wiki/Richard_Taylor" title="Richard Taylor">Richard Taylor</a> at <a href="/wiki/Princeton" title="Princeton">Princeton</a> and winning the <a href="/wiki/Shaw_Prize" title="Shaw Prize">Shaw Prize</a>.</p>
                </div>
                """,
            Sections: [],
            Categories: ["English mathematicians"],
            InternalLinks: ["Fermat's Last Theorem", "Richard Taylor", "Princeton", "Shaw Prize"],
            WikidataQid: "Q184433",
            ShortDescription: "British mathematician"));

        wikidata.Add("Andrew Wiles", new WikidataEntityOntology("Q184433", [WikidataQids.Human], [], [WikidataQids.Mathematician]));
        wikidata.Add("Richard Taylor", new WikidataEntityOntology("Q451982", [WikidataQids.Human], [], [WikidataQids.Mathematician]));
        wikidata.Add("Princeton", new WikidataEntityOntology("Q138518", [WikidataQids.City], [], []));
        wikidata.Add("Shaw Prize", new WikidataEntityOntology("Q262432", [WikidataQids.Award], [], []));
        wikidata.Add("Fermat's Last Theorem", new WikidataEntityOntology("Q132469", [WikidataQids.Theorem], [], []));

        await using var store = new InMemorySqliteDictionaryAdapter();
        var baseClassifier = new MathsTermClassifier();
        var builder = new DictionaryBuilderRole(
            wiki,
            store,
            new RecordingRateLimiter(),
            new CapturingProgressObserver(),
            new HeuristicPageClassifierAdapter(baseClassifier),
            new MathsAreaExtractor(baseClassifier),
            new MathsTermExtractor(baseClassifier),
            new DomainEntityExtractor(baseClassifier),
            Logger.None,
            contentExtractor: null,
            wikidataGateway: wikidata);

        await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds: [new SeedPageFragment("Andrew Wiles", null, SeedKind.Term)],
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 5,
            MaxDepth: 0));

        var person = await store.GetPersonAsync("Andrew Wiles");
        Assert.NotNull(person);
        Assert.Equal("Q184433", person!.WikidataQid);
        Assert.Contains("Fermat's Last Theorem", person.RelatedDomainTitles);
        Assert.DoesNotContain("Richard Taylor", person.RelatedDomainTitles);
        Assert.DoesNotContain("Princeton", person.RelatedDomainTitles);
        Assert.DoesNotContain("Shaw Prize", person.RelatedDomainTitles);
        Assert.Equal(1, wikidata.QidBatchCalls);
        Assert.Equal(1, wikidata.TitleBatchCalls);
    }

    [Fact]
    public async Task Step1AuditFixes_SubstructuresQuantifierMergingAndConstructionOtherTopic()
    {
        var baseClassifier = new MathsTermClassifier();
        var classifier = new HeuristicPageClassifierAdapter(baseClassifier);
        var extractor = new MathsTermExtractor(baseClassifier);

        var idealPage = new WikipediaPageContent(
            9001, "Ideal (ring theory)", "Ideal (ring theory)", MathsTerm.BuildWikipediaUrl("Ideal (ring theory)"),
            "<p>In ring theory, an ideal of a ring is a special subset of its elements.</p><div class=\"mw-heading mw-heading2\"><h2 id=\"Definition\">Definition</h2></div><p>A left ideal is a subset I of R closed under addition and left multiplication.</p>",
            [new WikipediaSection(1, 1, 2, "1", "Definition", "Definition")],
            ["Algebraic_structures", "Ring_theory"], []);
        Assert.Equal(PageKind.DefinedMathsObject, (await classifier.ClassifyAsync(idealPage)).Kind);

        var acfPage = new WikipediaPageContent(
            9002, "Algebraically closed field", "Algebraically closed field", MathsTerm.BuildWikipediaUrl("Algebraically closed field"),
            "<p>In mathematics, a field F is algebraically closed if every non-constant polynomial with coefficients in F has a root in F.</p>",
            [], ["Field_theory", "Algebraic_structures"], []);
        Assert.Equal(PageKind.DefinedMathsObject, (await classifier.ClassifyAsync(acfPage)).Kind);

        var constructionSurvey = new WikipediaPageContent(
            9003, "Construction of the real numbers", "Construction of the real numbers", MathsTerm.BuildWikipediaUrl("Construction of the real numbers"),
            "<p>In mathematics, there are several equivalent ways of constructing the real numbers.</p>",
            [], ["Real_numbers"], []);
        Assert.Equal(PageKind.OtherTopic, (await classifier.ClassifyAsync(constructionSurvey)).Kind);

        // Quantifier continuation merging ("for all x in g." merges onto preceding axiom)
        var lieHtml = """
            <div class="mw-parser-output">
              <div class="mw-heading mw-heading2"><h2 id="Definition">Definition</h2></div>
              <p>A Lie algebra satisfies the following axioms:</p>
              <dl>
                <dt>Alternativity:</dt>
                <dd>[x, x] = 0</dd>
                <dd>for all x in g.</dd>
                <dt>Jacobi identity:</dt>
                <dd>[x, [y, z]] + [y, [z, x]] + [z, [x, y]] = 0</dd>
                <dd>for all x, y, z in g.</dd>
              </dl>
            </div>
            """;
        var liePage = new WikipediaPageContent(
            9004, "Lie algebra", "Lie algebra", MathsTerm.BuildWikipediaUrl("Lie algebra"),
            lieHtml, [new WikipediaSection(1, 1, 2, "1", "Definition", "Definition")],
            ["Lie_algebras"], [], WikidataQid: "Q664495");

        var lieTerm = extractor.Extract(liePage, ["Algebra"], kind: TermKind.AxiomatisedStructure);
        Assert.Equal("Q664495", lieTerm.WikidataQid);
        Assert.Equal(2, lieTerm.Axioms.Count);
        Assert.Contains("for all x in g.", lieTerm.Axioms[0]);
        Assert.Contains("for all x, y, z in g.", lieTerm.Axioms[1]);

        await using var sqlite = SqliteMathsDictionaryStore.CreateInMemory();
        await sqlite.InitializeAsync();
        await sqlite.UpsertTermAsync(lieTerm);
        var loaded = await sqlite.GetTermAsync("Lie algebra");
        Assert.Equal("Q664495", loaded?.WikidataQid);
    }
}
