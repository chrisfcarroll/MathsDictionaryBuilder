using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class MathsAreaExtractorTests
{
    private readonly FakeWikipediaAdapter _fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();
    private readonly MathsAreaExtractor _extractor = new(new MathsTermClassifier());

    [Fact]
    public void ExtractAreasFromSection_MathematicsAreasOfMathematics_ExtractsAllSubheadingsAndBaseTerms()
    {
        var mathsPage = _fixtures.GetRequiredFixture("Mathematics");

        var areas = _extractor.ExtractAreasFromSection(mathsPage, "Areas_of_mathematics");

        Assert.Equal(7, areas.Count);

        var names = areas.Select(a => a.Name).ToList();
        Assert.Contains("Number theory", names);
        Assert.Contains("Geometry", names);
        Assert.Contains("Algebra", names);
        Assert.Contains("Calculus and analysis", names);
        Assert.Contains("Discrete mathematics", names);
        Assert.Contains("Mathematical logic and set theory", names);
        Assert.Contains("Computational mathematics", names);

        foreach (var area in areas)
        {
            Assert.False(string.IsNullOrWhiteSpace(area.TopLevelDescription), $"Missing description for {area.Name}");
            Assert.NotEmpty(area.BaseTerms);
            Assert.Contains("#" + area.SectionAnchor, area.WikipediaUrl);
        }

        var numberTheory = areas.Single(a => a.Name == "Number theory");
        Assert.Equal("Number theory", numberTheory.MainArticleTitle);
        Assert.Contains("Number theory", numberTheory.BaseTerms);
        Assert.Contains("Prime number", numberTheory.BaseTerms.Select(t => t.TrimEnd('s')));

        var algebra = areas.Single(a => a.Name == "Algebra");
        Assert.Equal("Algebra", algebra.MainArticleTitle);
        Assert.Contains(algebra.BaseTerms, t => t.Contains("Group", StringComparison.OrdinalIgnoreCase) || t.Contains("Algebra", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void ExtractAreasFromSection_UnknownAnchor_ReturnsEmpty()
    {
        var mathsPage = _fixtures.GetRequiredFixture("Mathematics");

        var areas = _extractor.ExtractAreasFromSection(mathsPage, "Nonexistent_section_xyz");

        Assert.Empty(areas);
    }
}
