using System.Text.RegularExpressions;
using WikiMaths.Models;

namespace WikiMaths.Roles;

/// <summary>
/// Extracts non-term mathematical domain entities (<see cref="MathsPerson"/>, <see cref="MathsPublication"/>,
/// <see cref="OtherMathsTopic"/>) along with their linked mathematical domain objects.
/// </summary>
public sealed partial class DomainEntityExtractor
{
    private static readonly HashSet<string> NonDomainPersonLinks = new(StringComparer.OrdinalIgnoreCase)
    {
        "Mathematician", "Geometer", "Logician", "Statistician", "Polymath", "Scientist",
        "Philosopher", "Physicist", "Astronomer", "Child prodigy", "Lawyer", "Jurist",
        "Law", "Optics", "Mechanics", "Fluid dynamics", "Geodesy", "Epistemology",
        "Modern philosophy", "Systematic philosophy", "Early modern philosophy", "Philosophy of mind",
        "Neoplatonism", "Late antiquity", "Romanization of Ancient Greek", "Ancient Greek language",
        "Alexandria", "Royal Society", "Copley Medal", "Abel Prize", "Fields Medal",
        "Order of the British Empire", "MacArthur Fellows Program", "Regius Professor of Mathematics",
        "Göttingen Observatory"
    };

    private readonly MathsTermClassifier _classifier;

    public DomainEntityExtractor(MathsTermClassifier classifier)
    {
        _classifier = classifier;
    }

    public MathsPerson ExtractPerson(WikipediaPageContent page, DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var summary = string.Join("\n\n", leadBlocks.Paragraphs.Take(2).Select(p => p.PlainText));

        var related = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { MathsTerm.NormalizeKey(page.Title) };

        void Collect(IEnumerable<string> titles)
        {
            foreach (var raw in titles)
            {
                var norm = MathsTerm.NormalizeKey(raw);
                if (_classifier.IsCandidateTermTitle(norm) &&
                    IsLikelyMathematicalDomainLink(norm) &&
                    seen.Add(norm))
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
        return new MathsPerson(
            PageTitle: MathsTerm.NormalizeKey(page.Title),
            Name: name,
            WikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl) ? MathsTerm.BuildWikipediaUrl(page.Title) : page.CanonicalUrl,
            Summary: summary,
            RelatedDomainTitles: related,
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public MathsPublication ExtractPublication(WikipediaPageContent page, DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var summary = string.Join("\n\n", leadBlocks.Paragraphs.Take(2).Select(p => p.PlainText));
        var related = CollectLeadLinks(page, leadBlocks);

        return new MathsPublication(
            PageTitle: MathsTerm.NormalizeKey(page.Title),
            Title: CleanDisplayName(page),
            WikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl) ? MathsTerm.BuildWikipediaUrl(page.Title) : page.CanonicalUrl,
            Summary: summary,
            RelatedDomainTitles: related,
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public OtherMathsTopic ExtractOtherTopic(WikipediaPageContent page, DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var summary = string.Join("\n\n", leadBlocks.Paragraphs.Take(2).Select(p => p.PlainText));
        var referenced = CollectLeadLinks(page, leadBlocks);

        return new OtherMathsTopic(
            PageTitle: MathsTerm.NormalizeKey(page.Title),
            Title: CleanDisplayName(page),
            WikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl) ? MathsTerm.BuildWikipediaUrl(page.Title) : page.CanonicalUrl,
            Summary: summary,
            ReferencedTitles: referenced,
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow);
    }

    public static bool IsLikelyMathematicalDomainLink(string normalizedTitle)
    {
        if (NonDomainPersonLinks.Contains(normalizedTitle))
        {
            return false;
        }

        return !NonDomainInstitutionOrTitleRegex().IsMatch(normalizedTitle);
    }

    private List<string> CollectLeadLinks(WikipediaPageContent page, WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        var self = MathsTerm.NormalizeKey(page.Title);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { self };
        var result = new List<string>();
        foreach (var raw in leadBlocks.Paragraphs.SelectMany(p => p.LinkedPageTitles))
        {
            var norm = MathsTerm.NormalizeKey(raw);
            if (_classifier.IsCandidateTermTitle(norm) && IsLikelyMathematicalDomainLink(norm) && seen.Add(norm))
            {
                result.Add(norm);
            }
        }

        return result;
    }

    private static string CleanDisplayName(WikipediaPageContent page)
    {
        var display = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.DisplayTitle));
        return string.IsNullOrWhiteSpace(display) ? MathsTerm.NormalizeKey(page.Title) : display;
    }

    private static bool IsWorkOrContributionSection(string heading) =>
        heading.Contains("Work", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Contribution", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Research", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Mathematics", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Publications", StringComparison.OrdinalIgnoreCase) ||
        heading.Contains("Selected works", StringComparison.OrdinalIgnoreCase);

    [GeneratedRegex(@"^\d+\s+[A-Z]|\((crater|moon|asteroid|planet|lunar crater)\)$|\b(University|College|Institute|Academy|Society|Observatory|Ministry|Parliament|Government|School|Department|Hospital|Museum|Library|Cathedral|Church|Abbey|Prize|Medal|Award|Fellowship|Fellows|Knight|Order of the|Professor|Chair|Emperor|King|Queen|Prince|Duke|Pope|Tsar|Czar|Bishop|Cardinal|President|Prime Minister|War|Revolution|Empire|Kingdom|Republic|Caliphate|City|County|Province|State of|Athens|Moon|Authorial voice|Academic genealogy|people|language|dialect|alphabet|Romanization|Antiquity|Dynasty|Calendar|Politics|Economics|Theology|Philosophy of|Religion|Astronomy|Biology|Chemistry|Medicine|Physics|Optics|Mechanics|Acoustics|Meteorology|Geodesy|of Russia|of France|of England|of Prussia)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NonDomainInstitutionOrTitleRegex();
}
