using WikiMaths.Models;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class MathTermExtractorTests
{
    private readonly FakeWikipediaAdapter _fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();
    private readonly MathTermExtractor _extractor = new(new MathTermClassifier());

    [Fact]
    public void Extract_GroupRealFixture_ExtractsDefinitionAxiomsOperationsGlossAndToc()
    {
        var page = _fixtures.GetRequiredFixture("Group (mathematics)");

        var term = _extractor.Extract(page, ["Algebra"]);

        Assert.Equal("Group (mathematics)", term.PageTitle);
        Assert.Contains("set", term.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("binary operation", term.TextDefinition, StringComparison.OrdinalIgnoreCase);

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
    public void Extract_VectorSpaceRealFixture_ExtractsTableAxiomsAndListOperations()
    {
        var page = _fixtures.GetRequiredFixture("Vector space");

        var term = _extractor.Extract(page, ["Algebra"]);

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
        var metric = _extractor.Extract(_fixtures.GetRequiredFixture("Metric space"));
        Assert.Contains("ordered pair", metric.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("metric", metric.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("distance", metric.GlossOrLeadSection, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("](https://en.wikipedia.org/wiki/", metric.MarkdownDefinition);
        Assert.NotEmpty(metric.Axioms);
        Assert.Contains("- Definition and illustration", metric.TableOfContentsMarkdown);

        var ring = _extractor.Extract(_fixtures.GetRequiredFixture("Ring (mathematics)"));
        Assert.Contains("addition", ring.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("multiplication", ring.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(ring.Axioms);
        Assert.Contains("Algebraic structure", ring.GlossOrLeadSection, StringComparison.OrdinalIgnoreCase);

        var field = _extractor.Extract(_fixtures.GetRequiredFixture("Field (mathematics)"));
        Assert.Contains("addition", field.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(field.Axioms);
        // Field has both shortdescription and an "Alternative definitions" section
        Assert.False(field.IsGlossFallbackToLead);
        Assert.False(string.IsNullOrWhiteSpace(field.GlossOrLeadSection));
    }

    [Fact]
    public void Extract_PrimeNumberRealFixture_HandlesTermWithoutAxioms()
    {
        var prime = _extractor.Extract(_fixtures.GetRequiredFixture("Prime number"));

        Assert.Contains("natural number", prime.TextDefinition, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("](https://en.wikipedia.org/wiki/", prime.MarkdownDefinition);
        Assert.Empty(prime.Axioms);
        Assert.Empty(prime.MarkdownAxioms);
        Assert.Contains("Number divisible only by 1 and itself", prime.GlossOrLeadSection);
        Assert.Contains("- Definition and examples", prime.TableOfContentsMarkdown);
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

        var term = _extractor.Extract(page);

        Assert.True(term.IsGlossFallbackToLead);
        Assert.Contains("most general algebraic structure", term.GlossOrLeadSection);
        Assert.DoesNotContain("must NOT appear", term.GlossOrLeadSection);
    }

    [Fact]
    public void Extract_AxiomsWithoutWikiLinks_LeavesMarkdownAxiomsEmptyPerSpec4121()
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

        var term = _extractor.Extract(page);

        Assert.Equal(2, term.Axioms.Count);
        Assert.Empty(term.MarkdownAxioms);
    }
}
