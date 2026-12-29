using WikiMaths.Models;
using WikiMaths.Roles;
using WikiMaths.Tests.TestAdapters;
using Xunit;

namespace WikiMaths.Tests;

public sealed class MathsTermClassifierTests
{
    private readonly MathsTermClassifier _classifier = new();
    private readonly FakeWikipediaAdapter _fixtures = FakeWikipediaAdapter.LoadAllRealFixtures();

    [Theory]
    [InlineData("Group (mathematics)", true)]
    [InlineData("Vector space", true)]
    [InlineData("Prime number", true)]
    [InlineData("Metric space", true)]
    [InlineData("Binary operation", true)]
    [InlineData("File:Ulam150_full.png", false)]
    [InlineData("Category:Mathematics", false)]
    [InlineData("Help:IPA", false)]
    [InlineData("Renaissance", false)]
    [InlineData("19th century", false)]
    [InlineData("1942", false)]
    [InlineData("ISBN", false)]
    [InlineData("List of prime numbers", false)]
    [InlineData("History of mathematics", false)]
    [InlineData("Matrix (film)", false)]
    public void IsCandidateTermTitle_FiltersCorrectly(string title, bool expected)
    {
        Assert.Equal(expected, _classifier.IsCandidateTermTitle(title));
    }

    [Theory]
    [InlineData("Group (mathematics)")]
    [InlineData("Vector space")]
    [InlineData("Ring (mathematics)")]
    [InlineData("Metric space")]
    [InlineData("Prime number")]
    [InlineData("Number theory")]
    [InlineData("Set (mathematics)")]
    [InlineData("Binary operation")]
    [InlineData("Field (mathematics)")]
    [InlineData("Number")]
    [InlineData("Natural number")]
    [InlineData("Peano axioms")]
    public void IsMathematicalPage_RealMathsFixtures_ReturnsTrue(string fixtureTitle)
    {
        var page = _fixtures.GetRequiredFixture(fixtureTitle);
        Assert.True(_classifier.IsMathematicalPage(page));
    }

    [Fact]
    public void IsMathematicalPage_BiographyPage_ReturnsFalse()
    {
        var bio = new WikipediaPageContent(
            PageId: 500,
            Title: "Carl Friedrich Gauss",
            DisplayTitle: "Carl Friedrich Gauss",
            CanonicalUrl: "https://en.wikipedia.org/wiki/Carl_Friedrich_Gauss",
            HtmlContent: "<p>Johann Carl Friedrich Gauss was a German mathematician.</p>",
            Sections: [],
            Categories: ["1777_births", "1855_deaths", "German_mathematicians"],
            InternalLinks: []);

        Assert.False(_classifier.IsMathematicalPage(bio));
    }

    [Fact]
    public void IsMathematicalPage_NonMathsPage_ReturnsFalse()
    {
        var city = new WikipediaPageContent(
            PageId: 501,
            Title: "Paris",
            DisplayTitle: "Paris",
            CanonicalUrl: "https://en.wikipedia.org/wiki/Paris",
            HtmlContent: "<p>Paris is the capital and largest city of France.</p>",
            Sections: [],
            Categories: ["Capitals_in_Europe", "Cities_in_France"],
            InternalLinks: []);

        Assert.False(_classifier.IsMathematicalPage(city));
    }
}
