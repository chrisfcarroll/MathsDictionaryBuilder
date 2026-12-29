using WikiMaths.Models;

namespace WikiMaths.Roles;

public sealed class MathAreaExtractor
{
    private readonly MathTermClassifier _classifier;

    public MathAreaExtractor(MathTermClassifier classifier)
    {
        _classifier = classifier;
    }

    /// <summary>
    /// Extracts direct child subheadings under <paramref name="sectionAnchor"/> (or the section itself if it has none)
    /// as <see cref="MathArea"/> records with top-level descriptions and candidate base terms.
    /// </summary>
    public IReadOnlyList<MathArea> ExtractAreasFromSection(
        WikipediaPageContent page,
        string? sectionAnchor,
        DateTimeOffset? scrapedAtUtc = null)
    {
        ArgumentNullException.ThrowIfNull(page);
        var timestamp = scrapedAtUtc ?? DateTimeOffset.UtcNow;
        var results = new List<MathArea>();

        if (string.IsNullOrWhiteSpace(sectionAnchor))
        {
            // Whole page treated as a single area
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

        // If the target section has no subheadings, treat the target section itself as an area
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
            var mainArticle = hatnotes.Count > 0 ? MathTerm.NormalizeKey(hatnotes[0]) : null;
            var url = $"{MathTerm.BuildWikipediaUrl(page.Title)}#{sec.Anchor}";

            results.Add(new MathArea(
                Name: areaName,
                SourcePageTitle: MathTerm.NormalizeKey(page.Title),
                SectionAnchor: sec.Anchor,
                MainArticleTitle: mainArticle,
                WikipediaUrl: url,
                TopLevelDescription: description,
                BaseTerms: baseTerms,
                ScrapedAtUtc: timestamp));
        }

        return results;
    }

    private MathArea BuildSingleAreaFromLead(WikipediaPageContent page, DateTimeOffset timestamp)
    {
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var hatnotes = WikipediaHtmlParser.ExtractHatnoteArticleTitles(leadHtml);
        var blocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var description = string.Join("\n\n", blocks.Paragraphs.Select(p => p.PlainText));
        var areaName = MathTerm.NormalizeKey(page.Title);
        var baseTerms = CollectBaseTerms(hatnotes, blocks, areaName);

        return new MathArea(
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
            var norm = MathTerm.NormalizeKey(title);
            if (_classifier.IsCandidateTermTitle(norm) && seen.Add(norm))
            {
                baseTerms.Add(norm);
            }
        }

        // Main article links from hatnotes are top-priority base terms/seeds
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

        // Avoid excluding the area's own concept page (e.g., "Number theory" is a real page),
        // so we keep hatnote main article in BaseTerms. Ensure non-empty fallback if areaName itself is valid.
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
