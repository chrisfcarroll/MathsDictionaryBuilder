using WikiMaths.Models;

namespace WikiMaths.Roles;

/// <summary>
/// Extracts non-term mathematical domain entities (<see cref="MathPerson"/>, <see cref="MathPublication"/>,
/// <see cref="OtherMathTopic"/>) along with their linked mathematical domain objects.
/// </summary>
public sealed class DomainEntityExtractor
{
    private readonly MathTermClassifier _classifier;

    public DomainEntityExtractor(MathTermClassifier classifier)
    {
        _classifier = classifier;
    }

    public MathPerson ExtractPerson(WikipediaPageContent page, DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var summary = string.Join("\n\n", leadBlocks.Paragraphs.Take(2).Select(p => p.PlainText));

        // Gather related mathematical domain entities from the lead and work/contributions sections
        var related = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { MathTerm.NormalizeKey(page.Title) };

        void Collect(IEnumerable<string> titles)
        {
            foreach (var raw in titles)
            {
                var norm = MathTerm.NormalizeKey(raw);
                if (_classifier.IsCandidateTermTitle(norm) && seen.Add(norm))
                {
                    related.Add(norm);
                }
            }
        }

        Collect(leadBlocks.Paragraphs.SelectMany(p => p.LinkedPageTitles));

        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (IsWorkOrContributionSection(line))
            {
                var secHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: true);
                var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);
                Collect(blocks.Paragraphs.SelectMany(p => p.LinkedPageTitles));
                Collect(blocks.ListItems.SelectMany(li => li.LinkedPageTitles));
            }
        }

        var name = CleanDisplayName(page);
        return new MathPerson(
            PageTitle: MathTerm.NormalizeKey(page.Title),
            Name: name,
            WikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl) ? MathTerm.BuildWikipediaUrl(page.Title) : page.CanonicalUrl,
            Summary: summary,
            RelatedDomainTitles: related,
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public MathPublication ExtractPublication(WikipediaPageContent page, DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var summary = string.Join("\n\n", leadBlocks.Paragraphs.Take(2).Select(p => p.PlainText));
        var related = CollectLeadLinks(page, leadBlocks);

        return new MathPublication(
            PageTitle: MathTerm.NormalizeKey(page.Title),
            Title: CleanDisplayName(page),
            WikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl) ? MathTerm.BuildWikipediaUrl(page.Title) : page.CanonicalUrl,
            Summary: summary,
            RelatedDomainTitles: related,
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public OtherMathTopic ExtractOtherTopic(WikipediaPageContent page, DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var summary = string.Join("\n\n", leadBlocks.Paragraphs.Take(2).Select(p => p.PlainText));
        var referenced = CollectLeadLinks(page, leadBlocks);

        return new OtherMathTopic(
            PageTitle: MathTerm.NormalizeKey(page.Title),
            Title: CleanDisplayName(page),
            WikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl) ? MathTerm.BuildWikipediaUrl(page.Title) : page.CanonicalUrl,
            Summary: summary,
            ReferencedTitles: referenced,
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow);
    }

    private List<string> CollectLeadLinks(WikipediaPageContent page, WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        var self = MathTerm.NormalizeKey(page.Title);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { self };
        var result = new List<string>();
        foreach (var raw in leadBlocks.Paragraphs.SelectMany(p => p.LinkedPageTitles))
        {
            var norm = MathTerm.NormalizeKey(raw);
            if (_classifier.IsCandidateTermTitle(norm) && seen.Add(norm))
            {
                result.Add(norm);
            }
        }

        return result;
    }

    private static string CleanDisplayName(WikipediaPageContent page)
    {
        var display = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.DisplayTitle));
        return string.IsNullOrWhiteSpace(display) ? MathTerm.NormalizeKey(page.Title) : display;
    }

    private static bool IsWorkOrContributionSection(string heading) =>
        heading.Contains("Work", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Contribution", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Research", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Mathematics", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Legacy", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Publications", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Selected works", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("See also", StringComparison.OrdinalIgnoreCase);
}
