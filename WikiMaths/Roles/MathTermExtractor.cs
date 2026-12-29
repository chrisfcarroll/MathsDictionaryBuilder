using System.Text;
using System.Text.RegularExpressions;
using WikiMaths.Models;

namespace WikiMaths.Roles;

public sealed partial class MathTermExtractor
{
    private readonly MathTermClassifier _classifier;

    public MathTermExtractor(MathTermClassifier classifier)
    {
        _classifier = classifier;
    }

    public MathTerm Extract(
        WikipediaPageContent page,
        IReadOnlyList<string>? areas = null,
        DateTimeOffset? scrapedAtUtc = null,
        TermKind kind = TermKind.Object,
        double classificationConfidence = 1.0,
        string classificationSource = "Heuristic")
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);

        // Locate key sections by heading
        var definitionSectionIdx = FindDefinitionSectionIndex(page.Sections);
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks = null;
        if (definitionSectionIdx >= 0)
        {
            var defHtml = WikipediaHtmlParser.ExtractSectionHtml(
                page.HtmlContent,
                page.Sections,
                definitionSectionIdx,
                includeSubsections: false);
            defSectionBlocks = WikipediaHtmlParser.ParseBlocks(defHtml);

            // If parent "Definition" section has no direct paragraphs, OR has a dedicated
            // "Classic definition" / "Formal definition" child subsection (e.g., Field (mathematics)),
            // prefer or combine with that child subsection so formal definition and axioms are captured.
            if (definitionSectionIdx + 1 < page.Sections.Count &&
                page.Sections[definitionSectionIdx + 1].TocLevel > page.Sections[definitionSectionIdx].TocLevel)
            {
                var sub = page.Sections[definitionSectionIdx + 1];
                var subLine = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sub.Line));
                var isFormalSub = subLine.Contains("definition", StringComparison.OrdinalIgnoreCase);

                if (defSectionBlocks.Paragraphs.Count == 0 || isFormalSub)
                {
                    var subHtml = WikipediaHtmlParser.ExtractSectionHtml(
                        page.HtmlContent,
                        page.Sections,
                        definitionSectionIdx + 1,
                        includeSubsections: false);
                    var subBlocks = WikipediaHtmlParser.ParseBlocks(subHtml);
                    if (subBlocks.Paragraphs.Count > 0)
                    {
                        defSectionBlocks = subBlocks;
                    }
                }
            }
        }

        var (textDef, mdDef, defLinks) = ExtractDefinition(defSectionBlocks, leadBlocks);
        var (axioms, mdAxioms, axiomLinks) = ExtractAxioms(page, defSectionBlocks, leadBlocks);
        var (operations, mdOperations, opLinks) = ExtractOperations(page, defSectionBlocks, leadBlocks);
        var (glossOrLead, isFallbackToLead) = ExtractGlossOrLead(page, leadBlocks);
        var tocMarkdown = BuildTableOfContentsMarkdown(page.Sections);

        var normalizedSelf = MathTerm.NormalizeKey(page.Title);
        var referencedTerms = new List<string>();
        var seenTerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { normalizedSelf };

        void AddCandidates(IEnumerable<string> titles)
        {
            foreach (var raw in titles)
            {
                var norm = MathTerm.NormalizeKey(raw);
                if (_classifier.IsCandidateTermTitle(norm) && seenTerms.Add(norm))
                {
                    referencedTerms.Add(norm);
                }
            }
        }

        AddCandidates(defLinks);
        AddCandidates(axiomLinks);
        AddCandidates(opLinks);
        AddCandidates(leadBlocks.Paragraphs.SelectMany(p => p.LinkedPageTitles));

        var displayName = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.DisplayTitle));
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = page.Title;
        }

        return MathTerm.Create(
            kind: kind,
            pageTitle: normalizedSelf,
            displayName: displayName,
            wikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl)
                ? MathTerm.BuildWikipediaUrl(normalizedSelf)
                : page.CanonicalUrl,
            textDefinition: textDef,
            markdownDefinition: mdDef,
            axioms: axioms,
            markdownAxioms: mdAxioms,
            operations: operations,
            markdownOperations: mdOperations,
            glossOrLeadSection: glossOrLead,
            isGlossFallbackToLead: isFallbackToLead,
            tableOfContentsMarkdown: tocMarkdown,
            referencedTermTitles: referencedTerms,
            areas: areas is not null ? [.. areas] : [],
            scrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow,
            classificationConfidence: classificationConfidence,
            classificationSource: classificationSource);
    }

    public static string BuildTableOfContentsMarkdown(IReadOnlyList<WikipediaSection> sections)
    {
        if (sections.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        foreach (var sec in sections)
        {
            var indentLevel = Math.Max(0, sec.TocLevel - 1);
            var cleanLine = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sec.Line));
            if (string.IsNullOrWhiteSpace(cleanLine))
            {
                continue;
            }

            if (sb.Length > 0)
            {
                sb.AppendLine();
            }

            sb.Append(new string(' ', indentLevel * 2));
            sb.Append("- ");
            sb.Append(cleanLine);
        }

        return sb.ToString();
    }

    private static int FindDefinitionSectionIndex(IReadOnlyList<WikipediaSection> sections)
    {
        // Prefer exact "Definition" or "Formal definition" subsection first (e.g., Group -> 1.2 Definition, Metric space -> 1.2 Definition)
        for (var i = 0; i < sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sections[i].Line));
            if (line.Equals("Definition", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("Formal definition", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("Classic definition", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        // Next match headings starting with "Definition" (e.g. "Definition and basic properties", "Definition and examples")
        for (var i = 0; i < sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sections[i].Line));
            if (line.StartsWith("Definition", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    private static (string Plain, string Markdown, List<string> Links) ExtractDefinition(
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks,
        WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        var candidateParagraphs = new List<WikipediaHtmlParser.ExtractedText>();

        if (defSectionBlocks is not null && defSectionBlocks.Paragraphs.Count > 0)
        {
            // Skip meta-intro paragraphs like "In this article, vectors are represented in boldface..."
            foreach (var p in defSectionBlocks.Paragraphs)
            {
                if (IsMetaNotationNote(p.PlainText) && defSectionBlocks.Paragraphs.Count > 1)
                {
                    continue;
                }

                candidateParagraphs.Add(p);
                // Usually the first substantive paragraph (or two if short) contains the core definition
                if (candidateParagraphs.Count >= 1 && p.PlainText.Length >= 80)
                {
                    break;
                }

                if (candidateParagraphs.Count >= 2)
                {
                    break;
                }
            }
        }

        if (candidateParagraphs.Count == 0 && leadBlocks.Paragraphs.Count > 0)
        {
            candidateParagraphs.Add(leadBlocks.Paragraphs[0]);
        }

        var plain = string.Join("\n\n", candidateParagraphs.Select(p => p.PlainText));
        var md = string.Join("\n\n", candidateParagraphs.Select(p => p.MarkdownText));
        var links = candidateParagraphs
            .SelectMany(p => p.LinkedPageTitles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (plain, md, links);
    }

    private static bool IsMetaNotationNote(string text) =>
        text.StartsWith("In this article", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Throughout this article", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Not to be confused with", StringComparison.OrdinalIgnoreCase);

    private static (IReadOnlyList<string> Plain, IReadOnlyList<string> Markdown, List<string> Links) ExtractAxioms(
        WikipediaPageContent page,
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks,
        WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        var extractedItems = new List<WikipediaHtmlParser.ExtractedText>();

        // 1. Check dedicated "Axioms" / "Postulates" section if present
        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (line.Contains("Axiom", StringComparison.OrdinalIgnoreCase) &&
                !line.Contains("consequence", StringComparison.OrdinalIgnoreCase) &&
                !line.Contains("relaxed", StringComparison.OrdinalIgnoreCase))
            {
                var secHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
                var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);
                var found = ExtractStructuredListOrTable(blocks);
                if (found.Count > 0)
                {
                    extractedItems.AddRange(found);
                    break;
                }
            }
        }

        // 2. Otherwise inspect the Definition section for a paragraph cueing axioms/requirements/conditions
        //    followed immediately by <dl>, <ol>, <ul>, or <table class="wikitable">
        if (extractedItems.Count == 0 && defSectionBlocks is not null)
        {
            extractedItems.AddRange(ExtractCuedItems(defSectionBlocks, AxiomCueRegex(), includeTables: true));
        }

        // 3. Fallback: check the lead section for an explicit axiom cue + list/dl/table
        if (extractedItems.Count == 0)
        {
            extractedItems.AddRange(ExtractCuedItems(leadBlocks, AxiomCueRegex(), includeTables: true));
        }

        return FinalizeItemList(extractedItems);
    }

    private static (IReadOnlyList<string> Plain, IReadOnlyList<string> Markdown, List<string> Links) ExtractOperations(
        WikipediaPageContent page,
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks,
        WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        var extractedItems = new List<WikipediaHtmlParser.ExtractedText>();

        // 1. Check dedicated "Operations" / "Basic operations" / "Algebraic operations" section
        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (OperationHeadingRegex().IsMatch(line))
            {
                var secHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
                var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);
                var found = ExtractStructuredListOrTable(blocks);
                if (found.Count > 0)
                {
                    extractedItems.AddRange(found);
                    break;
                }

                if (blocks.Paragraphs.Count > 0)
                {
                    extractedItems.AddRange(blocks.Paragraphs.Take(3));
                    break;
                }
            }
        }

        // 2. Inspect Definition section for list/dl items explicitly defining operations
        //    (e.g., Vector space: "The binary operation, called vector addition...", "The binary function, called scalar multiplication...")
        if (extractedItems.Count == 0 && defSectionBlocks is not null)
        {
            extractedItems.AddRange(ExtractOperationItemsFromBlocks(defSectionBlocks));
        }

        // 3. Inspect Lead section for explicit operation list/mentions if still empty
        if (extractedItems.Count == 0)
        {
            extractedItems.AddRange(ExtractOperationItemsFromBlocks(leadBlocks));
        }

        return FinalizeItemList(extractedItems);
    }

    private static List<WikipediaHtmlParser.ExtractedText> ExtractOperationItemsFromBlocks(
        WikipediaHtmlParser.SectionBlocks blocks)
    {
        var results = new List<WikipediaHtmlParser.ExtractedText>();

        // Check if any list/definition-list items describe operations (e.g. "binary operation", "scalar multiplication", "addition", "multiplication")
        for (var i = 0; i < blocks.OrderedBlocks.Count; i++)
        {
            var blk = blocks.OrderedBlocks[i];
            if (blk.Kind is WikipediaHtmlParser.BlockKind.UnorderedList or
                WikipediaHtmlParser.BlockKind.OrderedList or
                WikipediaHtmlParser.BlockKind.DefinitionList)
            {
                // Skip blocks explicitly cued as axioms
                if (i > 0 &&
                    blocks.OrderedBlocks[i - 1].Kind == WikipediaHtmlParser.BlockKind.Paragraph &&
                    AxiomCueRegex().IsMatch(blocks.OrderedBlocks[i - 1].Items[0].PlainText) &&
                    !OperationCueRegex().IsMatch(blocks.OrderedBlocks[i - 1].Items[0].PlainText))
                {
                    continue;
                }

                foreach (var item in blk.Items)
                {
                    if (OperationItemRegex().IsMatch(item.PlainText))
                    {
                        results.Add(item);
                    }
                }
            }
        }

        if (results.Count > 0)
        {
            return results;
        }

        // If no structured list of operations, look for explicit inline operation definitions in paragraphs
        // (e.g. Group: "together with a binary operation on G, here denoted '·', that combines any two elements...")
        foreach (var p in blocks.Paragraphs)
        {
            var sentences = SplitSentences(p.PlainText, p.MarkdownText, p.LinkedPageTitles);
            foreach (var s in sentences)
            {
                if (InlineOperationSentenceRegex().IsMatch(s.PlainText))
                {
                    results.Add(s);
                }
            }

            if (results.Count > 0)
            {
                break;
            }
        }

        return results;
    }

    private static List<WikipediaHtmlParser.ExtractedText> ExtractCuedItems(
        WikipediaHtmlParser.SectionBlocks blocks,
        Regex cueRegex,
        bool includeTables)
    {
        var results = new List<WikipediaHtmlParser.ExtractedText>();
        for (var i = 0; i < blocks.OrderedBlocks.Count; i++)
        {
            var blk = blocks.OrderedBlocks[i];
            if (blk.Kind != WikipediaHtmlParser.BlockKind.Paragraph)
            {
                continue;
            }

            var paraText = blk.Items[0].PlainText;
            if (!cueRegex.IsMatch(paraText))
            {
                continue;
            }

            // Collect immediately following list / definition list / table blocks
            var candidate = new List<WikipediaHtmlParser.ExtractedText>();
            for (var j = i + 1; j < blocks.OrderedBlocks.Count; j++)
            {
                var next = blocks.OrderedBlocks[j];
                if (next.Kind is WikipediaHtmlParser.BlockKind.DefinitionList
                    or WikipediaHtmlParser.BlockKind.OrderedList
                    or WikipediaHtmlParser.BlockKind.UnorderedList
                    || (includeTables && next.Kind == WikipediaHtmlParser.BlockKind.Table))
                {
                    candidate.AddRange(next.Items);
                }
                else
                {
                    break;
                }
            }

            // Skip list blocks that actually define operations (e.g. Vector space lists vector addition
            // and scalar multiplication between the intro paragraph and the 8-axiom table)
            if (candidate.Count > 0 &&
                !candidate.All(item => OperationDefinitionLeadRegex().IsMatch(item.PlainText)))
            {
                results.AddRange(candidate);
                break;
            }
        }

        return results;
    }

    private static List<WikipediaHtmlParser.ExtractedText> ExtractStructuredListOrTable(
        WikipediaHtmlParser.SectionBlocks blocks)
    {
        if (blocks.DefinitionItems.Count > 0)
        {
            return [.. blocks.DefinitionItems];
        }

        if (blocks.ListItems.Count > 0)
        {
            return [.. blocks.ListItems];
        }

        if (blocks.TableRows.Count > 0)
        {
            return [.. blocks.TableRows];
        }

        return [];
    }

    /// <summary>
    /// Populates Markdown hypertext items only when at least one item links to a Wikipedia term.
    /// </summary>
    private static (IReadOnlyList<string> Plain, IReadOnlyList<string> Markdown, List<string> Links) FinalizeItemList(
        List<WikipediaHtmlParser.ExtractedText> items)
    {
        if (items.Count == 0)
        {
            return ([], [], []);
        }

        var plain = items.Select(i => i.PlainText).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        var hasAnyLinks = items.Any(i => i.HasWikiLinks);
        var markdown = hasAnyLinks
            ? items.Select(i => i.MarkdownText).Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
            : [];
        var links = items.SelectMany(i => i.LinkedPageTitles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (plain, markdown, links);
    }

    private static (string GlossOrLead, bool IsFallbackToLead) ExtractGlossOrLead(
        WikipediaPageContent page,
        WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        // 1. Check for an explicit "Alternative definition(s)" / "Alternate definition(s)" / "Informal definition" section
        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (AlternateDefinitionHeadingRegex().IsMatch(line))
            {
                var altHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
                var altBlocks = WikipediaHtmlParser.ParseBlocks(altHtml);
                if (altBlocks.Paragraphs.Count > 0)
                {
                    var shortDesc = WikipediaHtmlParser.ExtractShortDescription(page.HtmlContent);
                    var altText = string.Join("\n\n", altBlocks.Paragraphs.Take(2).Select(p => p.PlainText));
                    var combined = string.IsNullOrWhiteSpace(shortDesc)
                        ? altText
                        : $"{shortDesc}\n\n{altText}";
                    return (combined, false);
                }
            }
        }

        // 2. Check for Wikipedia short explanatory gloss (<div class="shortdescription">)
        var gloss = WikipediaHtmlParser.ExtractShortDescription(page.HtmlContent);
        if (!string.IsNullOrWhiteSpace(gloss))
        {
            return (gloss, false);
        }

        // Fallback: entire lead section before the first ToC heading
        var fullLead = string.Join("\n\n", leadBlocks.Paragraphs.Select(p => p.PlainText));
        return (fullLead, true);
    }

    private static List<WikipediaHtmlParser.ExtractedText> SplitSentences(
        string plain,
        string markdown,
        IReadOnlyList<string> links)
    {
        // Keep full paragraph as single item if concise; otherwise extract matching sentences
        if (plain.Length <= 320)
        {
            return [new WikipediaHtmlParser.ExtractedText(plain, markdown, links, links.Count > 0)];
        }

        var results = new List<WikipediaHtmlParser.ExtractedText>();
        var plainSentences = SentenceSplitRegex().Split(plain);
        var mdSentences = SentenceSplitRegex().Split(markdown);

        for (var i = 0; i < plainSentences.Length; i++)
        {
            var p = plainSentences[i].Trim();
            if (string.IsNullOrWhiteSpace(p))
            {
                continue;
            }

            var m = i < mdSentences.Length ? mdSentences[i].Trim() : p;
            var hasLink = m.Contains("](https://en.wikipedia.org/wiki/", StringComparison.Ordinal);
            results.Add(new WikipediaHtmlParser.ExtractedText(p, m, hasLink ? links : [], hasLink));
        }

        return results;
    }

    [GeneratedRegex(@"\b(axioms?|postulates?|conditions?|requirements?)\b.*\b(satisfied|satisfy|obey|hold|following|below|listed)\b|\b(following|these)\b.*\b(axioms?|postulates?|conditions?|requirements?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AxiomCueRegex();

    [GeneratedRegex(@"^((Basic|Elementary|Algebraic|Arithmetic|Set|Vector|Matrix|Group|Ring|Field)\s+)?Operations?$", RegexOptions.IgnoreCase)]
    private static partial Regex OperationHeadingRegex();

    [GeneratedRegex(@"\b(operations?|binary\s+operations?|binary\s+functions?|unary\s+operations?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationCueRegex();

    [GeneratedRegex(@"\b(binary\s+operation|binary\s+function|unary\s+operation|ternary\s+operation|scalar\s+multiplication|vector\s+addition|addition|multiplication|subtraction|division|composition|dot\s+product|cross\s+product|inner\s+product|outer\s+product|union|intersection|complement|negation|conjugation|transposition|differentiation|integration)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationItemRegex();

    [GeneratedRegex(@"^(The\s+|A\s+)?(binary|unary|ternary)\s+(operation|function)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationDefinitionLeadRegex();

    [GeneratedRegex(@"\b(equipped\s+with|together\s+with|endowed\s+with|with\s+(a|two|three))\b.*\b(operation|addition|multiplication|function|metric|distance|map)\b", RegexOptions.IgnoreCase)]
    private static partial Regex InlineOperationSentenceRegex();

    [GeneratedRegex(@"^(Alternative|Alternate|Equivalent|Informal)\s+(definitions?|characterizations?|overview)$", RegexOptions.IgnoreCase)]
    private static partial Regex AlternateDefinitionHeadingRegex();

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z])")]
    private static partial Regex SentenceSplitRegex();
}
