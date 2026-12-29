using WikiMaths.Models;

namespace WikiMaths.Roles;

public sealed class MathsAreaExtractor
{
    private readonly MathsTermClassifier _classifier;

    public MathsAreaExtractor(MathsTermClassifier classifier)
    {
        _classifier = classifier;
    }

    /// <summary>
    /// Extracts direct child subheadings under <paramref name="sectionAnchor"/> (or the section itself if it has none)
    /// as <see cref="MathsArea"/> records with top-level descriptions and candidate base terms.
    /// </summary>
    public IReadOnlyList<MathsArea> ExtractAreasFromSection(
        WikipediaPageContent page,
        string? sectionAnchor,
        DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        var timestamp = scrapedAtUtc ?? DateTimeOffset.UtcNow;
        var results = new List<MathsArea>();

        if (string.IsNullOrWhiteSpace(sectionAnchor))
        {
            results.Add(BuildSingleAreaFromLead(page, timestamp));
            return results;
        }

        var parentIdx = FindSectionByAnchor(page.Sections, sectionAnchor);
        if (parentIdx < 0)
        {
            return results;
        }

        var parent = page.Sections[parentIdx];
        var childLevel = parent.TocLevel + 1;
        var childIndices = new List<int>();

        for (var i = parentIdx + 1; i < page.Sections.Count; i++)
        {
            var sec = page.Sections[i];
            if (sec.TocLevel <= parent.TocLevel)
            {
                break;
            }

            if (sec.TocLevel == childLevel)
            {
                childIndices.Add(i);
            }
        }

        if (childIndices.Count == 0)
        {
            childIndices.Add(parentIdx);
        }

        foreach (var idx in childIndices)
        {
            var sec = page.Sections[idx];
            var secHtml = WikipediaHtmlParser.ExtractSectionHtml(
                page.HtmlContent,
                page.Sections,
                idx,
                includeSubsections: true);

            var hatnotes = WikipediaHtmlParser.ExtractHatnoteArticleTitles(secHtml);
            var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);

            var description = string.Join("\n\n", blocks.Paragraphs.Select(p => p.PlainText));
            var areaName = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sec.Line));

            var baseTerms = CollectBaseTerms(hatnotes, blocks, areaName);
            var mainArticle = hatnotes.Count > 0 ? MathsTerm.NormalizeKey(hatnotes[0]) : null;
            var url = $"{MathsTerm.BuildWikipediaUrl(page.Title)}#{sec.Anchor}";

            results.Add(new MathsArea(
                Name: areaName,
                SourcePageTitle: MathsTerm.NormalizeKey(page.Title),
                SectionAnchor: sec.Anchor,
                MainArticleTitle: mainArticle,
                WikipediaUrl: url,
                TopLevelDescription: description,
                BaseTerms: baseTerms,
                ScrapedAtUtc: timestamp));
        }

        return results;
    }

    private MathsArea BuildSingleAreaFromLead(WikipediaPageContent page, DateTimeOffset timestamp)
    {
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var hatnotes = WikipediaHtmlParser.ExtractHatnoteArticleTitles(leadHtml);
        var blocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var description = string.Join("\n\n", blocks.Paragraphs.Select(p => p.PlainText));
        var areaName = MathsTerm.NormalizeKey(page.Title);
        var baseTerms = CollectBaseTerms(hatnotes, blocks, areaName);

        return new MathsArea(
            Name: areaName,
            SourcePageTitle: areaName,
            SectionAnchor: string.Empty,
            MainArticleTitle: areaName,
            WikipediaUrl: page.CanonicalUrl,
            TopLevelDescription: description,
            BaseTerms: baseTerms,
            ScrapedAtUtc: timestamp);
    }

    private List<string> CollectBaseTerms(
        IReadOnlyList<string> hatnotes,
        WikipediaHtmlParser.SectionBlocks blocks,
        string areaName)
    {
        var baseTerms = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string title)
        {
            var norm = MathsTerm.NormalizeKey(title);
            if (_classifier.IsCandidateTermTitle(norm) && seen.Add(norm))
            {
                baseTerms.Add(norm);
            }
        }

        foreach (var h in hatnotes)
        {
            TryAdd(h);
        }

        foreach (var p in blocks.Paragraphs)
        {
            foreach (var link in p.LinkedPageTitles)
            {
                TryAdd(link);
            }
        }

        foreach (var li in blocks.ListItems)
        {
            foreach (var link in li.LinkedPageTitles)
            {
                TryAdd(link);
            }
        }

        if (baseTerms.Count == 0 && _classifier.IsCandidateTermTitle(areaName))
        {
            baseTerms.Add(areaName);
        }

        return baseTerms;
    }

    private static int FindSectionByAnchor(IReadOnlyList<WikipediaSection> sections, string anchor)
    {
        var normalizedAnchor = anchor.Trim().Replace(' ', '_');
        for (var i = 0; i < sections.Count; i++)
        {
            if (sections[i].Anchor.Equals(normalizedAnchor, StringComparison.OrdinalIgnoreCase) ||
                sections[i].Line.Equals(anchor.Replace('_', ' '), StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
