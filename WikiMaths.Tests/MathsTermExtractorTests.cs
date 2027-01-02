using WikiMaths.Models;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class MathsTermExtractorTests
{
    private readonly FakeWikipediaAdapter _fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();
    private readonly MathsTermExtractor _extractor = new(new MathsTermClassifier());

    [Fact]
    public void Extract_GroupRealFixture_ExtractsInformalFormalAxiomsOperationsGlossAndToc()
    {
        var page = _fixtures.GetRequiredFixture("Group (mathematics)");

        var term = _extractor.Extract(page, ["Algebra"], kind: TermKind.AxiomatisedStructure);

        Assert.IsType<AxiomatisedStructure>(term);
        Assert.Equal("Group (mathematics)", term.PageTitle);
        Assert.Equal(DefinitionForm.FormalAndAxiomatised, term.DefinitionForm);
        Assert.False(term.IsInformalOnly);
        Assert.False(string.IsNullOrWhiteSpace(term.InformalDefinition));
        Assert.NotEqual(term.InformalDefinition, term.FormalDefinition);
        Assert.Contains("set", term.FormalDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("binary operation", term.FormalDefinition, StringComparison.OrdinalIgnoreCase);

        Assert.Contains("[set](https://en.wikipedia.org/wiki/Set_(mathematics))", term.MarkdownDefinition);
        Assert.Contains("[binary operation](https://en.wikipedia.org/wiki/Binary_operation)", term.MarkdownDefinition);

        Assert.True(term.Axioms.Count >= 3, $"Expected >=3 group axioms, got {term.Axioms.Count}");
        Assert.Contains(term.Axioms, a => a.Contains("Associativity", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(term.Axioms, a => a.Contains("Identity", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(term.Axioms, a => a.Contains("Inverse", StringComparison.OrdinalIgnoreCase));

        Assert.NotEmpty(term.Operations);
        Assert.Contains(term.Operations, o => o.Contains("binary operation", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(term.MarkdownOperations);
        Assert.Contains(term.MarkdownOperations, o => o.Contains("](https://en.wikipedia.org/wiki/", StringComparison.Ordinal));

        Assert.False(string.IsNullOrWhiteSpace(term.GlossOrLeadSection));

        Assert.Contains("- Definition and illustration", term.TableOfContentsMarkdown);
        Assert.Contains("  - Definition", term.TableOfContentsMarkdown);
        Assert.Contains("- History", term.TableOfContentsMarkdown);

        Assert.Contains("Set (mathematics)", term.ReferencedTermTitles);
        Assert.Contains("Binary operation", term.ReferencedTermTitles);
    }

    [Fact]
    public void Extract_NumberRealFixture_CapturesInformalOnlyWithoutFormalDefinition()
    {
        var page = _fixtures.GetRequiredFixture("Number");

        var term = _extractor.Extract(page, ["Number theory"], kind: TermKind.InformalObject);

        Assert.IsType<InformalMathsObject>(term);
        Assert.Equal(DefinitionForm.InformalOnly, term.DefinitionForm);
        Assert.True(term.IsInformalOnly);
        Assert.Contains("count, measure", term.InformalDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("](https://en.wikipedia.org/wiki/", term.MarkdownInformalDefinition);
        Assert.Empty(term.FormalDefinition);
        Assert.Empty(term.Axioms);
    }

    [Fact]
    public void Extract_NaturalNumberAndRealNumberFixtures_ExtractPeanoAndRealAxioms()
    {
        var natural = _extractor.Extract(_fixtures.GetRequiredFixture("Natural number"), ["Number theory"], kind: TermKind.AxiomatisedStructure);
        Assert.IsType<AxiomatisedStructure>(natural);
        Assert.False(string.IsNullOrWhiteSpace(natural.InformalDefinition));
        Assert.NotEmpty(natural.Axioms);
        Assert.True(natural.DefinitionForm is DefinitionForm.Axiomatised or DefinitionForm.FormalAndAxiomatised);

        var real = _extractor.Extract(_fixtures.GetRequiredFixture("Real number"), ["Number theory"], kind: TermKind.AxiomatisedStructure);
        Assert.IsType<AxiomatisedStructure>(real);
        Assert.NotEmpty(real.Axioms);
        Assert.True(real.DefinitionForm is DefinitionForm.Axiomatised or DefinitionForm.FormalAndAxiomatised);
    }

    [Fact]
    public void Extract_EuclideanSpaceRealFixture_SkipsHistorySubsectionAndUsesTechnicalDefinition()
    {
        var page = _fixtures.GetRequiredFixture("Euclidean space");

        var term = _extractor.Extract(page, ["Geometry"], kind: TermKind.AxiomatisedStructure);

        Assert.IsType<AxiomatisedStructure>(term);
        Assert.DoesNotContain("Ancient Greeks introduced", term.FormalDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.False(string.IsNullOrWhiteSpace(term.FormalDefinition));
        Assert.NotEqual(term.InformalDefinition, term.FormalDefinition);
    }

    [Fact]
    public void WikipediaHtmlParser_RendersMathMlFractionsAndStripsPronunciationIpa()
    {
        var html = """
            <p>A Cartesian system (UK: <span class="IPA">/kɑːrˈtiːzjən/</span>, US: <span class="IPA">/kɑːrˈtiːʒən/</span>) uses the fraction <math><mfrac><mi>p</mi><mi>q</mi></mfrac></math>.</p>
            """;

        var extracted = WikipediaHtmlParser.ConvertFragment(html);

        Assert.Contains("p/q", extracted.PlainText);
        Assert.DoesNotContain("kɑːr", extracted.PlainText);
        Assert.DoesNotContain("UK:", extracted.PlainText);
    }

    [Fact]
    public void Extract_VectorSpaceRealFixture_ExtractsTableAxiomsAndListOperations()
    {
        var page = _fixtures.GetRequiredFixture("Vector space");

        var term = _extractor.Extract(page, ["Algebra"], kind: TermKind.AxiomatisedStructure);

        Assert.IsType<AxiomatisedStructure>(term);
        Assert.Contains("field", term.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("https://en.wikipedia.org/wiki/Field_(mathematics)", term.MarkdownDefinition);

        Assert.True(term.Axioms.Count >= 8, $"Expected >=8 vector space axioms, got {term.Axioms.Count}");
        Assert.Contains(term.Axioms, a => a.Contains("Associativity", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(term.Axioms, a => a.Contains("Distributivity", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(term.MarkdownAxioms);
        Assert.Contains(term.MarkdownAxioms, a => a.Contains("](https://en.wikipedia.org/wiki/", StringComparison.Ordinal));

        Assert.True(term.Operations.Count >= 2, $"Expected >=2 vector space operations, got {term.Operations.Count}");
        Assert.Contains(term.Operations, o => o.Contains("vector addition", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(term.Operations, o => o.Contains("scalar multiplication", StringComparison.OrdinalIgnoreCase));
        Assert.NotEmpty(term.MarkdownOperations);
        Assert.Contains(term.MarkdownOperations, o => o.Contains("[scalar multiplication](https://en.wikipedia.org/wiki/Scalar_multiplication)", StringComparison.OrdinalIgnoreCase));

        Assert.Contains("- Examples", term.TableOfContentsMarkdown);
        Assert.Contains("  - Arrows in the plane", term.TableOfContentsMarkdown);
    }

    [Fact]
    public void Extract_MetricSpaceAndRingAndFieldRealFixtures_ExtractStructuredFields()
    {
        var metric = _extractor.Extract(_fixtures.GetRequiredFixture("Metric space"), kind: TermKind.AxiomatisedStructure);
        Assert.Contains("ordered pair", metric.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("metric", metric.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("distance", metric.GlossOrLeadSection, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("](https://en.wikipedia.org/wiki/", metric.MarkdownDefinition);
        Assert.NotEmpty(metric.Axioms);
        Assert.Contains("- Definition and illustration", metric.TableOfContentsMarkdown);

        var ring = _extractor.Extract(_fixtures.GetRequiredFixture("Ring (mathematics)"), kind: TermKind.AxiomatisedStructure);
        Assert.Contains("addition", ring.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("multiplication", ring.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(ring.Axioms);
        Assert.Contains("Algebraic structure", ring.GlossOrLeadSection, StringComparison.OrdinalIgnoreCase);

        var field = _extractor.Extract(_fixtures.GetRequiredFixture("Field (mathematics)"), kind: TermKind.AxiomatisedStructure);
        Assert.Contains("addition", field.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(field.Axioms);
        Assert.False(field.IsGlossFallbackToLead);
        Assert.False(string.IsNullOrWhiteSpace(field.GlossOrLeadSection));
    }

    [Fact]
    public void Extract_PrimeNumberRealFixture_HandlesDefinedObjectWithoutAxioms()
    {
        var prime = _extractor.Extract(_fixtures.GetRequiredFixture("Prime number"), kind: TermKind.DefinedObject);

        Assert.IsType<DefinedMathsObject>(prime);
        Assert.Equal(DefinitionForm.Formal, prime.DefinitionForm);
        Assert.False(string.IsNullOrWhiteSpace(prime.InformalDefinition));
        Assert.Contains("natural number", prime.FormalDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.NotEqual(prime.InformalDefinition, prime.FormalDefinition);
        Assert.Contains("](https://en.wikipedia.org/wiki/", prime.MarkdownDefinition);
        Assert.Empty(prime.Axioms);
        Assert.Empty(prime.MarkdownAxioms);
        Assert.Contains("Number divisible only by 1 and itself", prime.GlossOrLeadSection);
        Assert.Contains("- Definition and examples", prime.TableOfContentsMarkdown);
    }

    [Fact]
    public void Extract_LeadOnlyFormalDefinition_DoesNotDuplicateInformalAndFormalColumns()
    {
        var html = "<p>In mathematics, a Diophantine equation is a polynomial equation with integer coefficients.</p>";
        var page = new WikipediaPageContent(
            1234,
            "Diophantine equation",
            "Diophantine equation",
            MathsTerm.BuildWikipediaUrl("Diophantine equation"),
            html,
            [],
            ["Diophantine_equations"],
            []);

        var term = _extractor.Extract(page, kind: TermKind.DefinedObject);

        Assert.Equal(DefinitionForm.Formal, term.DefinitionForm);
        Assert.False(string.IsNullOrWhiteSpace(term.FormalDefinition));
        Assert.Empty(term.InformalDefinition);
    }

    [Fact]
    public void Extract_PageWithoutGlossOrAlternateDefinition_FallsBackToFullLeadSectionBeforeFirstHeader()
    {
        var html = """
            <div class="mw-parser-output">
              <p>A <b>magma</b> is a <a href="/wiki/Set_(mathematics)" title="Set (mathematics)">set</a> equipped with a single closed binary operation.</p>
              <p>No additional axioms are imposed on the operation, making magmas the most general algebraic structure.</p>
              <div class="mw-heading mw-heading2"><h2 id="Properties">Properties</h2></div>
              <p>This paragraph is after the first header and must NOT appear in the lead fallback.</p>
            </div>
            """;

        var page = new WikipediaPageContent(
            PageId: 999,
            Title: "Magma (algebra)",
            DisplayTitle: "Magma (algebra)",
            CanonicalUrl: "https://en.wikipedia.org/wiki/Magma_(algebra)",
            HtmlContent: html,
            Sections: [new WikipediaSection(1, 1, 2, "1", "Properties", "Properties")],
            Categories: ["Algebraic structures"],
            InternalLinks: ["Set (mathematics)"]);

        var term = _extractor.Extract(page, kind: TermKind.AxiomatisedStructure);

        Assert.True(term.IsGlossFallbackToLead);
        Assert.Contains("most general algebraic structure", term.GlossOrLeadSection);
        Assert.DoesNotContain("must NOT appear", term.GlossOrLeadSection);
    }

    [Fact]
    public void Extract_AxiomsWithoutWikiLinks_LeavesMarkdownAxiomsEmpty()
    {
        var html = """
            <div class="mw-parser-output">
              <div class="mw-heading mw-heading2"><h2 id="Definition">Definition</h2></div>
              <p>A widget satisfies the following axioms:</p>
              <ul>
                <li>Closure: x * y is in W.</li>
                <li>Reflexivity: x = x.</li>
              </ul>
            </div>
            """;

        var page = new WikipediaPageContent(
            PageId: 1000,
            Title: "Widget (mathematics)",
            DisplayTitle: "Widget (mathematics)",
            CanonicalUrl: "https://en.wikipedia.org/wiki/Widget_(mathematics)",
            HtmlContent: html,
            Sections: [new WikipediaSection(1, 1, 2, "1", "Definition", "Definition")],
            Categories: ["Mathematics"],
            InternalLinks: []);

        var term = _extractor.Extract(page, kind: TermKind.AxiomatisedStructure);

        Assert.Equal(2, term.Axioms.Count);
        Assert.Empty(term.MarkdownAxioms);
    }

    [Fact]
    public void MathMlRenderer_AllMathElementsAcrossRealFixtures_RenderToPlainAndLatexWithoutErrors()
    {
        var fixturesDir = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        var total = 0;

        foreach (var file in Directory.GetFiles(fixturesDir, "*.json"))
        {
            var json = File.ReadAllText(file);
            var page = WikiMaths.ExternalRequiredAdapters.Wikipedia.WikipediaApiAdapter.ParseMediaWikiJson(
                json,
                Path.GetFileNameWithoutExtension(file).Replace('_', ' '));
            Assert.NotNull(page);

            foreach (System.Text.RegularExpressions.Match match in System.Text.RegularExpressions.Regex.Matches(
                         page!.HtmlContent,
                         @"<math\b[^>]*>.*?</math>",
                         System.Text.RegularExpressions.RegexOptions.Singleline | System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            {
                total++;
                Assert.True(MathMlRenderer.TryRender(match.Value, out var rendered), $"Failed rendering MathML in {Path.GetFileName(file)}");
                Assert.False(string.IsNullOrWhiteSpace(rendered.PlainText));
                Assert.False(string.IsNullOrWhiteSpace(rendered.Latex));
            }
        }

        Assert.True(total >= 3000, $"Expected >=3000 MathML elements across fixtures, found {total}");
    }

    [Fact]
    public void ConvertFragment_RendersLatexInMarkdownAndAsciiUnicodeInPlainTextAndStripsInlineTemplates()
    {
        var html = """
            <p>A fraction <math><mfrac><mi>p</mi><mi>q</mi></mfrac></math>, exponent <math><msup><mi>a</mi><mi>n</mi></msup></math>, area 10 km<sup>2</sup><sup class="noprint Inline-Template">[citation needed]</sup>.</p>
            """;

        var extracted = WikipediaHtmlParser.ConvertFragment(html);

        Assert.Contains("p/q", extracted.PlainText);
        Assert.Contains("a^n", extracted.PlainText);
        Assert.Contains("10 km^2", extracted.PlainText);
        Assert.DoesNotContain("$", extracted.PlainText);
        Assert.DoesNotContain("citation needed", extracted.PlainText);

        Assert.Contains(@"$\frac{p}{q}$", extracted.MarkdownText);
        Assert.Contains("$a^n$", extracted.MarkdownText);
        Assert.Contains("10 km<sup>2</sup>", extracted.MarkdownText);
        Assert.DoesNotContain("citation needed", extracted.MarkdownText);
    }

    [Fact]
    public void Extract_FermatAssociativeEquivalenceMetricPeanoRealRingSetNatural_FixturesProduceCleanMarkup()
    {
        var flt = _extractor.Extract(_fixtures.GetRequiredFixture("Fermat's Last Theorem"), kind: TermKind.Theorem);
        Assert.Contains("a^n + b^n = c^n", flt.FormalDefinition);
        Assert.Contains("$a^n + b^n = c^n$", flt.MarkdownFormalDefinition);

        var assoc = _extractor.Extract(_fixtures.GetRequiredFixture("Associative property"), kind: TermKind.Property);
        Assert.Contains("(x ∗ y) ∗ z = x ∗ (y ∗ z)", assoc.FormalDefinition);
        Assert.Contains(@"\ast", assoc.MarkdownFormalDefinition);

        var equiv = _extractor.Extract(_fixtures.GetRequiredFixture("Equivalence relation"), kind: TermKind.Relationship);
        Assert.Contains("a ∼ a", equiv.FormalDefinition);
        Assert.Contains(@"\sim", equiv.MarkdownFormalDefinition);

        var metric = _extractor.Extract(_fixtures.GetRequiredFixture("Metric space"), kind: TermKind.AxiomatisedStructure);
        Assert.Contains("function d: M × M → ℝ satisfying", metric.FormalDefinition);
        Assert.Contains(@"\mathbb{R}", metric.MarkdownFormalDefinition);
        Assert.DoesNotContain("Ifx", string.Join(" ", metric.Axioms));
        Assert.DoesNotContain("surface of the Earth", metric.InformalDefinition);
        Assert.Empty(metric.Operations);

        var peano = _extractor.Extract(_fixtures.GetRequiredFixture("Peano axioms"), kind: TermKind.AxiomatisedStructure);
        Assert.DoesNotContain("piˈɑːnoʊ", peano.InformalDefinition);
        Assert.DoesNotContain("[peˈaːno]", peano.InformalDefinition);

        var real = _extractor.Extract(_fixtures.GetRequiredFixture("Real number"), kind: TermKind.AxiomatisedStructure);
        Assert.Contains("The set ℝ is a field", real.FormalDefinition);
        Assert.Contains(@"\mathbb{R}", real.MarkdownFormalDefinition);
        Assert.Empty(real.Operations);

        var ring = _extractor.Extract(_fixtures.GetRequiredFixture("Ring (mathematics)"), kind: TermKind.AxiomatisedStructure);
        Assert.DoesNotContain(ring.Operations, op => ring.Axioms.Contains(op));

        var field = _extractor.Extract(_fixtures.GetRequiredFixture("Field (mathematics)"), kind: TermKind.AxiomatisedStructure);
        Assert.DoesNotContain(field.Operations, op => op.Contains("group under addition", StringComparison.OrdinalIgnoreCase));

        var set = _extractor.Extract(_fixtures.GetRequiredFixture("Set (mathematics)"), kind: TermKind.AxiomatisedStructure);
        Assert.Contains(set.Operations, op => op.StartsWith("Intersection:", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(set.Operations, op => op.StartsWith("Union:", StringComparison.OrdinalIgnoreCase));

        var natural = _extractor.Extract(_fixtures.GetRequiredFixture("Natural number"), kind: TermKind.AxiomatisedStructure);
        Assert.DoesNotContain("Formal definitions take", natural.FormalDefinition);
        Assert.Empty(natural.Operations);
    }

    [Theory]
    [InlineData("Universal property", "The tensor product satisfies a universal property unique up to unique isomorphism.", false, DefinitionKind.ByUniversalProperty)]
    [InlineData("Recursive definition", "The factorial is defined recursively with base case 0! = 1.", false, DefinitionKind.ByRecursion)]
    [InlineData("Set-theoretic construction", "Each natural number is constructed as the set of smaller natural numbers using von Neumann ordinals.", false, DefinitionKind.ByConstruction)]
    [InlineData("Dedekind cuts", "A real number can be constructed via Dedekind cuts of rational numbers.", false, DefinitionKind.ByConstruction)]
    [InlineData("Dedekind completeness", "Every nonempty subset of real numbers bounded above has a least upper bound.", false, DefinitionKind.ByAxiomatisation)]
    [InlineData("Alternative definition", "A field can equivalently be defined as a commutative division ring.", false, DefinitionKind.ByEquivalence)]
    [InlineData("Definition via open sets", "A topological space is an ordered pair (X, τ) satisfying the open-set axioms.", true, DefinitionKind.ByAxiomatisation)]
    [InlineData("Definition", "A function is differentiable if its derivative exists at every point in its domain.", false, DefinitionKind.ByProperty)]
    [InlineData("Overview", "Historical remarks on notation.", false, DefinitionKind.Other)]
    public void ClassifyDefinitionKind_CoversAllFormalDefinitionKinds(
        string heading,
        string text,
        bool hasAxioms,
        DefinitionKind expected)
    {
        IReadOnlyList<string> axioms = hasAxioms ? ["Axiom 1: Empty set is open."] : [];
        Assert.Equal(expected, MathsTermExtractor.ClassifyDefinitionKind(heading, text, axioms));
    }

    [Fact]
    public void Extract_NaturalNumberAndFieldFixtures_PopulateMultipleTypedDefinitions()
    {
        var natural = _extractor.Extract(_fixtures.GetRequiredFixture("Natural number"), ["Number theory"], kind: TermKind.AxiomatisedStructure);
        Assert.True(natural.Definitions.Count >= 3, $"Expected >=3 definitions for Natural number, got {natural.Definitions.Count}");
        Assert.Contains(natural.Definitions, d => d.Kind == DefinitionKind.Informal);
        Assert.Contains(natural.Definitions, d => d.Kind == DefinitionKind.ByAxiomatisation && d.Axioms.Count >= 5);
        Assert.Contains(natural.Definitions, d => d.Kind == DefinitionKind.ByConstruction && d.Axioms.Count == 0);
        Assert.DoesNotContain(natural.Definitions, d => d.PlainText.StartsWith("Formal definitions take", StringComparison.OrdinalIgnoreCase));

        var field = _extractor.Extract(_fixtures.GetRequiredFixture("Field (mathematics)"), ["Algebra"], kind: TermKind.AxiomatisedStructure);
        Assert.True(field.Definitions.Count >= 3, $"Expected >=3 definitions for Field, got {field.Definitions.Count}");
        Assert.Contains(field.Definitions, d => d.Kind == DefinitionKind.Informal);
        Assert.Contains(field.Definitions, d => d.Kind == DefinitionKind.ByAxiomatisation);
        Assert.Contains(field.Definitions, d => d.Kind == DefinitionKind.ByEquivalence);
        Assert.DoesNotContain(field.Definitions, d => string.Equals(d.SourceSection, "Consequences of the definition", StringComparison.OrdinalIgnoreCase));
        Assert.Single(field.Definitions, d => string.Equals(d.SourceSection, "Classic definition", StringComparison.OrdinalIgnoreCase) || string.Equals(d.SourceSection, "Definition", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Extract_TopologicalSpaceSubsections_ExtractsOpenSetAxiomsAndMultipleDefinitions()
    {
        var html = """
            <div class="mw-parser-output">
              <div class="shortdescription">Mathematical space with a notion of closeness</div>
              <p>In <a href="/wiki/Mathematics" title="Mathematics">mathematics</a>, a <b>topological space</b> is, roughly speaking, a geometrical space in which closeness is defined.</p>
              <div class="mw-heading mw-heading2"><h2 id="Definitions">Definitions</h2></div>
              <p>The utility of the notion of a topology is shown by the fact that there are several equivalent definitions of this structure.</p>
              <div class="mw-heading mw-heading3"><h3 id="Definition_via_neighbourhoods">Definition via neighbourhoods</h3></div>
              <p>A topology on a set X assigns to each point x a collection of neighbourhoods satisfying the following axioms:</p>
              <ol>
                <li>If N is a neighbourhood of x, then x is in N.</li>
                <li>Every superset of a neighbourhood of x is also a neighbourhood of x.</li>
              </ol>
              <div class="mw-heading mw-heading3"><h3 id="Definition_via_open_sets">Definition via open sets</h3></div>
              <p>A <b>topological space</b> is an ordered pair (X, τ), where X is a <a href="/wiki/Set_(mathematics)" title="Set (mathematics)">set</a> and τ is a collection of subsets of X, satisfying the following axioms:</p>
              <ol>
                <li>The <a href="/wiki/Empty_set" title="Empty set">empty set</a> and X itself belong to τ.</li>
                <li>Any arbitrary (finite or infinite) union of members of τ belongs to τ.</li>
                <li>The intersection of any finite number of members of τ belongs to τ.</li>
              </ol>
              <div class="mw-heading mw-heading3"><h3 id="Definition_via_closed_sets">Definition via closed sets</h3></div>
              <p>Using De Morgan's laws, a topological space can equivalently be defined via closed sets satisfying the dual axioms:</p>
              <ol>
                <li>The empty set and X are closed.</li>
                <li>Arbitrary intersections of closed sets are closed.</li>
                <li>Finite unions of closed sets are closed.</li>
              </ol>
            </div>
            """;

        var page = new WikipediaPageContent(
            PageId: 3001,
            Title: "Topological space",
            DisplayTitle: "Topological space",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Topological space"),
            HtmlContent: html,
            Sections:
            [
                new WikipediaSection(1, 1, 2, "1", "Definitions", "Definitions"),
                new WikipediaSection(2, 2, 3, "1.1", "Definition via neighbourhoods", "Definition_via_neighbourhoods"),
                new WikipediaSection(3, 2, 3, "1.2", "Definition via open sets", "Definition_via_open_sets"),
                new WikipediaSection(4, 2, 3, "1.3", "Definition via closed sets", "Definition_via_closed_sets")
            ],
            Categories: ["Topological spaces"],
            InternalLinks: ["Set (mathematics)", "Empty set"]);

        var term = _extractor.Extract(page, ["Topology"], kind: TermKind.AxiomatisedStructure);

        Assert.IsType<AxiomatisedStructure>(term);
        Assert.Equal(DefinitionForm.FormalAndAxiomatised, term.DefinitionForm);
        Assert.Contains("ordered pair", term.FormalDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(3, term.Axioms.Count);
        Assert.Contains(term.Axioms, a => a.Contains("empty set", StringComparison.OrdinalIgnoreCase));

        Assert.True(term.Definitions.Count >= 4, $"Expected informal + 3 formal definitions, got {term.Definitions.Count}");
        Assert.Contains(term.Definitions, d => d.Kind == DefinitionKind.Informal);
        Assert.Contains(term.Definitions, d => d.Kind == DefinitionKind.ByAxiomatisation && d.Axioms.Count == 3);
        Assert.Contains(term.Definitions, d => d.Kind == DefinitionKind.ByEquivalence && d.SourceSection == "Definition via closed sets");
    }

    [Theory]
    [InlineData("Differentiable function", "<p>In calculus, a differentiable function of one real variable is a function whose derivative exists at each point in its domain.</p>")]
    [InlineData("Linear equation", "<p>In mathematics, a linear equation is an equation that may be put in the form a_1 x_1 + ... + a_n x_n + b = 0.</p>")]
    [InlineData("Algebraic equation", "<p>In mathematics, an algebraic equation is an equation of the form P = 0, where P is a polynomial with coefficients in some field.</p>")]
    public void Extract_FormalLeadDefinitions_ClassifyAsFormalDefinedObjects(string title, string html)
    {
        var page = new WikipediaPageContent(
            PageId: 4001,
            Title: title,
            DisplayTitle: title,
            CanonicalUrl: MathsTerm.BuildWikipediaUrl(title),
            HtmlContent: html,
            Sections: [],
            Categories: ["Mathematics"],
            InternalLinks: []);

        var term = _extractor.Extract(page, kind: TermKind.DefinedObject);

        Assert.IsType<DefinedMathsObject>(term);
        Assert.Equal(DefinitionForm.Formal, term.DefinitionForm);
        Assert.False(string.IsNullOrWhiteSpace(term.FormalDefinition));
        Assert.Contains(term.Definitions, d => d.Kind == DefinitionKind.ByProperty);
    }

    [Fact]
    public void Extract_MatroidMetaIntroAndTheoremStatement_HandleChildDescentAndFormalStatement()
    {
        var matroidHtml = """
            <div class="mw-parser-output">
              <p>In combinatorics, a matroid abstracts linear independence.</p>
              <div class="mw-heading mw-heading2"><h2 id="Definition">Definition</h2></div>
              <p>There are many equivalent ways to define a (finite) matroid.</p>
              <div class="mw-heading mw-heading3"><h3 id="Independent_sets">Independent sets</h3></div>
              <p>A finite matroid M is a pair (E, I) satisfying the following axioms:</p>
              <ol>
                <li>The empty set is independent.</li>
                <li>Every subset of an independent set is independent.</li>
                <li>Augmentation property holds for independent sets.</li>
              </ol>
              <div class="mw-heading mw-heading2"><h2 id="Basic_constructions">Basic constructions</h2></div>
              <p>There are standard ways to make new matroids out of old ones.</p>
            </div>
            """;

        var matroidPage = new WikipediaPageContent(
            PageId: 4002,
            Title: "Matroid",
            DisplayTitle: "Matroid",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Matroid"),
            HtmlContent: matroidHtml,
            Sections:
            [
                new WikipediaSection(1, 1, 2, "1", "Definition", "Definition"),
                new WikipediaSection(2, 2, 3, "1.1", "Independent sets", "Independent_sets"),
                new WikipediaSection(3, 1, 2, "2", "Basic constructions", "Basic_constructions")
            ],
            Categories: ["Matroid_theory"],
            InternalLinks: []);

        var matroid = _extractor.Extract(matroidPage, ["Combinatorics"], kind: TermKind.AxiomatisedStructure);
        Assert.Equal(3, matroid.Axioms.Count);
        Assert.DoesNotContain("There are many equivalent ways", matroid.FormalDefinition);
        Assert.DoesNotContain(matroid.Definitions, d => string.Equals(d.SourceSection, "Basic constructions", StringComparison.OrdinalIgnoreCase));

        var flt = _extractor.Extract(_fixtures.GetRequiredFixture("Fermat's Last Theorem"), ["Number theory"], kind: TermKind.Theorem);
        Assert.Empty(flt.Axioms);
        Assert.Contains(flt.Definitions, d => d.Kind == DefinitionKind.FormalStatement);
    }

    [Fact]
    public void Extract_LieAlgebraColonDlParagraphAxiomsAndDenseSetDisjunctiveConditions()
    {
        var lieHtml = """
            <div class="mw-parser-output">
              <div class="mw-heading mw-heading2"><h2 id="Definition">Definition</h2></div>
              <p>A Lie algebra is a vector space g over a field F together with a binary operation [x, y] satisfying the following axioms:</p>
              <dl><dt>Bilinearity:</dt></dl>
              <p>[ax + by, z] = a[x, z] + b[y, z]</p>
              <dl><dt>Alternativity:</dt></dl>
              <p>[x, x] = 0 for all x in g.</p>
              <dl><dt>Jacobi identity:</dt></dl>
              <p>[x, [y, z]] + [y, [z, x]] + [z, [x, y]] = 0.</p>
            </div>
            """;

        var liePage = new WikipediaPageContent(
            PageId: 4003,
            Title: "Lie algebra",
            DisplayTitle: "Lie algebra",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Lie algebra"),
            HtmlContent: lieHtml,
            Sections: [new WikipediaSection(1, 1, 2, "1", "Definition", "Definition")],
            Categories: ["Lie_algebras"],
            InternalLinks: []);

        var lie = _extractor.Extract(liePage, ["Algebra"], kind: TermKind.AxiomatisedStructure);
        Assert.Equal(3, lie.Axioms.Count);
        Assert.Contains(lie.Axioms, a => a.StartsWith("Bilinearity:") && a.Contains("a[x, z]"));
        Assert.Contains(lie.Axioms, a => a.StartsWith("Alternativity:") && a.Contains("[x, x] = 0"));
        Assert.Contains(lie.Axioms, a => a.StartsWith("Jacobi identity:") && a.Contains("[x, [y, z]]"));

        var denseHtml = """
            <div class="mw-parser-output">
              <div class="mw-heading mw-heading2"><h2 id="Definition">Definition</h2></div>
              <p>A subset A is dense in X if any of the following equivalent conditions are satisfied:</p>
              <ul>
                <li>The closure of A is X.</li>
                <li>A intersects every non-empty open subset of X.</li>
              </ul>
            </div>
            """;

        var densePage = new WikipediaPageContent(
            PageId: 4004,
            Title: "Dense set",
            DisplayTitle: "Dense set",
            CanonicalUrl: MathsTerm.BuildWikipediaUrl("Dense set"),
            HtmlContent: denseHtml,
            Sections: [new WikipediaSection(1, 1, 2, "1", "Definition", "Definition")],
            Categories: ["Topological_spaces"],
            InternalLinks: []);

        var dense = _extractor.Extract(densePage, ["Topology"], kind: TermKind.DefinedObject);
        Assert.Empty(dense.Axioms);
    }
}
