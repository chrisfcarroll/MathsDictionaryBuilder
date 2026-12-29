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
}
