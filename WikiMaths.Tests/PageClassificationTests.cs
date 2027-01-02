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

    [Theory]
    [InlineData("Al-Jabr", "<div class=\"shortdescription\">Arabic mathematical treatise on algebra</div><p><i>Al-Kitab al-Mukhtasar fi Hisab al-Jabr wal-Muqabalah</i> is an Arabic mathematical treatise on algebra written by Muhammad ibn Musa al-Khwarizmi.</p>", "History_of_algebra|Mathematics_books", PageKind.Publication)]
    [InlineData("Formula", "<div class=\"shortdescription\">Mathematical expression in symbols</div><p>In science, a formula is a concise way of expressing information symbolically, as in a mathematical formula.</p>", "Mathematical_notation", PageKind.InformalMathsObject)]
    [InlineData("Parallel postulate", "<div class=\"shortdescription\">Fifth postulate in Euclidean geometry</div><p>In geometry, the parallel postulate is the fifth postulate in Euclid's Elements. It states that if a line segment intersects two straight lines forming two interior angles on the same side that are less than two right angles, then the two lines meet.</p>", "Euclidean_geometry|History_of_geometry", PageKind.AxiomatisedStructure)]
    [InlineData("Convex optimization", "<div class=\"shortdescription\">Subfield of mathematical optimization</div><p>Convex optimization is a subfield of mathematical optimization that studies the problem of minimizing convex functions over convex sets.</p>", "Convex_optimization|Mathematical_optimization", PageKind.Area)]
    [InlineData("Scheme (mathematics)", "<div class=\"shortdescription\">Mathematical structure in algebraic geometry</div><p>In algebraic geometry, a scheme is a mathematical structure that enlarges the notion of algebraic variety in several ways. Formally, a scheme is a locally ringed space that admits a covering by open sets isomorphic to affine schemes.</p>", "Scheme_theory|Algebraic_geometry", PageKind.DefinedMathsObject)]
    [InlineData("Differentiable function", "<div class=\"shortdescription\">Function whose derivative exists</div><p>In calculus, a differentiable function of one real variable is a function whose derivative exists at each point in its domain.</p>", "Differential_calculus|Types_of_functions", PageKind.DefinedMathsObject)]
    [InlineData("Linear equation", "<div class=\"shortdescription\">Algebraic equation of degree one</div><p>In mathematics, a linear equation is an equation that may be put in the form a_1 x_1 + ... + b = 0.</p>", "Linear_algebra|Equations", PageKind.DefinedMathsObject)]
    [InlineData("Algebraic equation", "<div class=\"shortdescription\">Equation setting a polynomial equal to zero</div><p>In mathematics, an algebraic equation is an equation of the form P = 0, where P is a polynomial.</p>", "Equations|Algebra", PageKind.DefinedMathsObject)]
    [InlineData("Lie algebra", "<div class=\"shortdescription\">Vector space with a Lie bracket operation</div><p>In mathematics, a Lie algebra is a vector space together with an operation called the Lie bracket that satisfies bilinearity, alternating property, and the Jacobi identity.</p>", "Lie_algebras", PageKind.AxiomatisedStructure)]
    [InlineData("Boolean algebra", "<div class=\"shortdescription\">Branch of algebra with truth values</div><p>In mathematics and mathematical logic, Boolean algebra is a branch of algebra.</p>", "Boolean_algebra", PageKind.Area)]
    [InlineData("Discrete mathematics", "<div class=\"shortdescription\">Study of discrete mathematical structures</div><p>Discrete mathematics is the study of mathematical structures that can be considered discrete.</p>", "Discrete_mathematics", PageKind.Area)]
    [InlineData("Multivariable calculus", "<div class=\"shortdescription\">Extension of calculus to multiple variables</div><p>Multivariable calculus is the extension of calculus in one variable to calculus with functions of several variables.</p>", "Multivariable_calculus", PageKind.Area)]
    [InlineData("Automated theorem proving", "<div class=\"shortdescription\">Subfield of automated reasoning and mathematical logic</div><p>Automated theorem proving is a subfield of automated reasoning and mathematical logic dealing with proving mathematical theorems by computer programs.</p>", "Automated_theorem_proving|Mathematical_proofs", PageKind.Area)]
    [InlineData("Mathematical logic", "<div class=\"shortdescription\">Subfield of mathematics exploring formal logic</div><p>Mathematical logic is the study of formal logic within mathematics.</p>", "Mathematical_logic|Philosophy_of_mathematics", PageKind.Area)]
    [InlineData("Rigour", "<div class=\"shortdescription\">Condition of stiffness or strictness</div><p>Rigour describes a condition of strictness in mathematical reasoning.</p>", "Mathematical_proofs", PageKind.OtherTopic)]
    [InlineData("Proof assistant", "<div class=\"shortdescription\">Software tool to assist with formal proofs</div><p>In computer science and mathematical logic, a proof assistant or interactive theorem prover is a software tool to assist with the development of formal proofs.</p>", "Proof_assistants|Mathematical_proofs", PageKind.OtherTopic)]
    [InlineData("Formal proof", "<div class=\"shortdescription\">Finite sequence of sentences in a formal system</div><p>In logic and mathematics, a formal proof or derivation is a finite sequence of sentences, each of which is an axiom or follows by a rule of inference.</p>", "Mathematical_proofs|Proof_theory", PageKind.DefinedMathsObject)]
    [InlineData("Continuous game", "<div class=\"shortdescription\">Game in game theory with continuous strategies</div><p>In mathematics, a continuous game is a generalization of a discrete game in which strategies are chosen from continuous spaces.</p>", "Game_theory", PageKind.DefinedMathsObject)]
    [InlineData("Finite group", "<div class=\"shortdescription\">Group with a finite underlying set</div><p>In abstract algebra, a finite group is a group whose underlying set is finite.</p>", "Finite_groups", PageKind.DefinedMathsObject)]
    [InlineData("Hypergraph", "<div class=\"shortdescription\">Generalization of a graph where edges join any number of vertices</div><p>In mathematics, a hypergraph is a generalization of a graph in which an edge can join any number of vertices.</p>", "Hypergraphs|Graph_theory", PageKind.DefinedMathsObject)]
    [InlineData("Algebraic structure", "<div class=\"shortdescription\">Set with operations satisfying axioms</div><p>In mathematics, an algebraic structure consists of a nonempty set A, a collection of operations on A, and a finite set of identities.</p>", "Algebraic_structures", PageKind.DefinedMathsObject)]
    [InlineData("Addition", "<div class=\"shortdescription\">Arithmetic operation of combining quantities</div><p>Addition is one of the four basic operations of arithmetic.</p>", "Elementary_arithmetic|Mathematics_education", PageKind.MathsOperation)]
    [InlineData("Multiplication", "<div class=\"shortdescription\">Arithmetic operation</div><p>Multiplication is one of the four elementary mathematical operations of arithmetic.</p>", "Elementary_arithmetic|Mathematics_education", PageKind.MathsOperation)]
    [InlineData("Golden ratio", "<div class=\"shortdescription\">Irrational mathematical constant</div><p>In mathematics, two quantities are in the golden ratio if their ratio is the same as the ratio of their sum to the larger of the two quantities.</p>", "Irrational_numbers|History_of_mathematics", PageKind.DefinedMathsObject)]
    [InlineData("Dense set", "<div class=\"shortdescription\">Subset whose closure is the whole space</div><p>In topology, a subset A of a topological space X is dense in X if every point x in X belongs to A or is a limit point of A.</p><div class=\"mw-heading mw-heading2\"><h2 id=\"Definition\">Definition</h2></div><p>A subset A is dense if any of the following equivalent conditions are satisfied:</p><ul><li>The closure of A is X.</li><li>A intersects every non-empty open subset of X.</li></ul>", "Topological_spaces", PageKind.DefinedMathsObject)]
    [InlineData("Serial number", "<div class=\"shortdescription\">Unique identifier assigned incrementally</div><p>A serial number is a unique identifier used to identify an item.</p>", "Serial_numbers|Identification_numbers", PageKind.Irrelevancy)]
    public async Task HeuristicClassifier_AuditFixes_ClassifyAllSixEdgeCasesCorrectly(
        string title,
        string html,
        string categoriesPipe,
        PageKind expectedKind)
    {
        var page = new WikipediaPageContent(
            PageId: 5001,
            Title: title,
            DisplayTitle: title,
            CanonicalUrl: MathsTerm.BuildWikipediaUrl(title),
            HtmlContent: html,
            Sections: [],
            Categories: categoriesPipe.Split('|'),
            InternalLinks: []);

        var result = await _heuristic.ClassifyAsync(page);
        Assert.Equal(expectedKind, result.Kind);
    }

    [Fact]
    public void DomainEntityExtractor_Person_DropsLegacySeeAlsoAsteroidsCratersAndBiographicalNames()
    {
        var html = """
            <div class="mw-parser-output">
              <p><b>Euclid</b> was an ancient Greek mathematician active in <a href="/wiki/Alexandria" title="Alexandria">Alexandria</a> who influenced <a href="/wiki/Apollonius_of_Perga" title="Apollonius of Perga">Apollonius of Perga</a> and <a href="/wiki/Albert_Einstein" title="Albert Einstein">Albert Einstein</a>.</p>
              <div class="mw-heading mw-heading2"><h2 id="Works">Works</h2></div>
              <p>He wrote <a href="/wiki/Euclid%27s_Elements" title="Euclid's Elements">Elements</a> on <a href="/wiki/Euclidean_geometry" title="Euclidean geometry">Euclidean geometry</a> and <a href="/wiki/Number_theory" title="Number theory">number theory</a>, later studied by <a href="/wiki/Adrien-Marie_Legendre" title="Adrien-Marie Legendre">Legendre</a> in <a href="/wiki/Paris" title="Paris">Paris</a>.</p>
              <div class="mw-heading mw-heading2"><h2 id="Legacy">Legacy</h2></div>
              <p>The asteroid <a href="/wiki/4354_Euclides" title="4354 Euclides">4354 Euclides</a>, <a href="/wiki/Euclides_(crater)" title="Euclides (crater)">Euclides (crater)</a> on the <a href="/wiki/Moon" title="Moon">Moon</a>, and <a href="/wiki/2002_Euler" title="2002 Euler">2002 Euler</a> are named after mathematicians.</p>
              <div class="mw-heading mw-heading2"><h2 id="See_also">See also</h2></div>
              <ul><li><a href="/wiki/Desargues_(crater)" title="Desargues (crater)">Desargues (crater)</a></li></ul>
            </div>
            """;

        var page = new WikipediaPageContent(
            PageId: 6001,
            Title: "Euclid",
            DisplayTitle: "Euclid",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Euclid"),
            HtmlContent: html,
            Sections:
            [
                new WikipediaSection(1, 1, 2, "1", "Works", "Works"),
                new WikipediaSection(2, 1, 2, "2", "Legacy", "Legacy"),
                new WikipediaSection(3, 1, 2, "3", "See also", "See_also")
            ],
            Categories: ["Ancient Greek mathematicians"],
            InternalLinks: ["Euclid's Elements", "Euclidean geometry", "Number theory", "4354 Euclides", "Euclides (crater)", "Moon", "Albert Einstein", "Adrien-Marie Legendre", "Apollonius of Perga", "Paris"]);

        var person = new DomainEntityExtractor(new MathsTermClassifier()).ExtractPerson(page);

        Assert.Contains("Euclid's Elements", person.RelatedDomainTitles);
        Assert.Contains("Euclidean geometry", person.RelatedDomainTitles);
        Assert.Contains("Number theory", person.RelatedDomainTitles);
        Assert.DoesNotContain("4354 Euclides", person.RelatedDomainTitles);
        Assert.DoesNotContain("2002 Euler", person.RelatedDomainTitles);
        Assert.DoesNotContain("Euclides (crater)", person.RelatedDomainTitles);
        Assert.DoesNotContain("Desargues (crater)", person.RelatedDomainTitles);
        Assert.DoesNotContain("Moon", person.RelatedDomainTitles);
        Assert.DoesNotContain("Albert Einstein", person.RelatedDomainTitles);
        Assert.DoesNotContain("Adrien-Marie Legendre", person.RelatedDomainTitles);
        Assert.DoesNotContain("Apollonius of Perga", person.RelatedDomainTitles);
        Assert.DoesNotContain("Paris", person.RelatedDomainTitles);
    }

    [Fact]
    public async Task DictionaryBuilder_RedirectAlias_TracksAliasSeparatelyWithoutInflatingTermCount()
    {
        var wiki = new FakeWikipediaAdapter();
        var canonical = new WikipediaPageContent(
            PageId: 7001,
            Title: "Set (mathematics)",
            DisplayTitle: "Set (mathematics)",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Set (mathematics)"),
            HtmlContent: """<div class="shortdescription">Mathematical collection of distinct objects</div><p>In mathematics, a <b>set</b> is a collection of different things.</p>""",
            Sections: [],
            Categories: ["Set_theory"],
            InternalLinks: []);
        wiki.AddPage(canonical);
        wiki.AddAlias("Sets", canonical);
        wiki.AddAlias("Set", canonical);

        await using var store = new InMemorySqliteDictionaryAdapter();
        var classifier = new MathsTermClassifier();
        var builder = new DictionaryBuilderRole(
            wiki,
            store,
            new RecordingRateLimiter(),
            new CapturingProgressObserver(),
            new HeuristicPageClassifierAdapter(classifier),
            new MathsAreaExtractor(classifier),
            new MathsTermExtractor(classifier),
            new DomainEntityExtractor(classifier),
            Logger.None);

        var summary = await builder.BuildAsync(new DictionaryBuildOptions(
            Seeds:
            [
                new SeedPageFragment("Sets", null, SeedKind.Term),
                new SeedPageFragment("Set", null, SeedKind.Term)
            ],
            Credentials: new WikipediaCredentials(null, null),
            MaxTerms: 10,
            MaxDepth: 0));

        Assert.Equal(1, summary.TermsCovered);
        Assert.Equal(1, await store.CountTermsAsync());
        var bookmark = await store.LoadBookmarkAsync();
        Assert.NotNull(bookmark);
        Assert.Single(bookmark!.CompletedTerms);
        Assert.Contains("Sets", bookmark.CompletedAliases);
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
