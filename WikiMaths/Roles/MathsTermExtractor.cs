using System.Text;
using System.Text.RegularExpressions;
using WikiMaths.Models;

namespace WikiMaths.Roles;

public sealed partial class MathsTermExtractor
{
    private readonly MathsTermClassifier _classifier;

    public MathsTermExtractor(MathsTermClassifier classifier)
    {
        _classifier = classifier;
    }

    public MathsTerm Extract(
        WikipediaPageContent page,
        IReadOnlyList<string>? areas = null,
        DateTimeOffset? scrapedAtUtc = null,
        TermKind kind = TermKind.DefinedObject,
        double classificationConfidence = 1.0,
        string classificationSource = "Heuristic")
    {
        ArgumentNullException.ThrowIfNull(page);

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var defSectionBlocks = ExtractDefinitionSectionBlocks(page);

        var (informalDef, mdInformalDef, informalLinks) = ExtractInformalDefinition(page, leadBlocks);
        var (formalDef, mdFormalDef, formalLinks) = ExtractFormalDefinition(defSectionBlocks, leadBlocks, kind);
        var (axioms, mdAxioms, axiomLinks) = ExtractAxioms(page, defSectionBlocks, leadBlocks);
        var (operations, mdOperations, opLinks) = ExtractOperations(page, defSectionBlocks, leadBlocks);
        var (glossOrLead, isFallbackToLead) = ExtractGlossOrLead(page, leadBlocks);
        var tocMarkdown = BuildTableOfContentsMarkdown(page.Sections);

        // Avoid storing verbatim duplicate copy-paste text in both informal and formal columns
        if (!string.IsNullOrWhiteSpace(formalDef) &&
            string.Equals(informalDef, formalDef, StringComparison.Ordinal))
        {
            informalDef = string.Empty;
            mdInformalDef = string.Empty;
        }

        var hasFormal = !string.IsNullOrWhiteSpace(formalDef);
        var hasAxioms = axioms.Count > 0;
        var definitionForm = (hasFormal, hasAxioms) switch
        {
            (true, true) => DefinitionForm.FormalAndAxiomatised,
            (true, false) => DefinitionForm.Formal,
            (false, true) => DefinitionForm.Axiomatised,
            (false, false) => DefinitionForm.InformalOnly
        };

        var normalizedSelf = MathsTerm.NormalizeKey(page.Title);
        var referencedTerms = new List<string>();
        var seenTerms = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { normalizedSelf };

        void AddCandidates(IEnumerable<string> titles)
        {
            foreach (var raw in titles)
            {
                var norm = MathsTerm.NormalizeKey(raw);
                if (_classifier.IsCandidateTermTitle(norm) && seenTerms.Add(norm))
                {
                    referencedTerms.Add(norm);
                }
            }
        }

        AddCandidates(formalLinks);
        AddCandidates(axiomLinks);
        AddCandidates(opLinks);
        AddCandidates(informalLinks);
        AddCandidates(leadBlocks.Paragraphs.SelectMany(p => p.LinkedPageTitles));

        var displayName = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.DisplayTitle));
        if (string.IsNullOrWhiteSpace(displayName))
        {
            displayName = page.Title;
        }

        return MathsTerm.Create(
            kind: kind,
            pageTitle: normalizedSelf,
            displayName: displayName,
            wikipediaUrl: string.IsNullOrWhiteSpace(page.CanonicalUrl)
                ? MathsTerm.BuildWikipediaUrl(normalizedSelf)
                : page.CanonicalUrl,
            informalDefinition: informalDef,
            markdownInformalDefinition: mdInformalDef,
            formalDefinition: formalDef,
            markdownFormalDefinition: mdFormalDef,
            definitionForm: definitionForm,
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

    public bool HasDefiningAxioms(WikipediaPageContent page)
    {
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var defBlocks = ExtractDefinitionSectionBlocks(page);

        var (axioms, _, _) = ExtractAxioms(page, defBlocks, leadBlocks);
        return axioms.Count > 0;
    }

    /// <summary>
    /// Shared single source of truth used by both extraction and classification to prevent
    /// DefinedMathsObject vs InformalOnly contradictions.
    /// </summary>
    public bool HasFormalDefinition(WikipediaPageContent page)
    {
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var defBlocks = ExtractDefinitionSectionBlocks(page);

        var (formal, _, _) = ExtractFormalDefinition(defBlocks, leadBlocks, TermKind.DefinedObject);
        return !string.IsNullOrWhiteSpace(formal);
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

    private static WikipediaHtmlParser.SectionBlocks? ExtractDefinitionSectionBlocks(WikipediaPageContent page)
    {
        var definitionSectionIdx = FindDefinitionSectionIndex(page.Sections);
        if (definitionSectionIdx < 0)
        {
            return null;
        }

        var defHtml = WikipediaHtmlParser.ExtractSectionHtml(
            page.HtmlContent,
            page.Sections,
            definitionSectionIdx,
            includeSubsections: false);
        var defSectionBlocks = WikipediaHtmlParser.ParseBlocks(defHtml);

        var parentLevel = page.Sections[definitionSectionIdx].TocLevel;

        // Inspect direct child subsections (skipping History / Motivation / Informal / Etymology)
        var bestChildIdx = -1;
        var bestChildScore = -1;

        for (var i = definitionSectionIdx + 1; i < page.Sections.Count; i++)
        {
            var sub = page.Sections[i];
            if (sub.TocLevel <= parentLevel)
            {
                break;
            }

            if (sub.TocLevel != parentLevel + 1)
            {
                continue;
            }

            var subLine = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sub.Line));
            if (NonFormalSubsectionHeadingRegex().IsMatch(subLine))
            {
                continue;
            }

            var score = subLine switch
            {
                _ when subLine.Equals("Technical definition", StringComparison.OrdinalIgnoreCase) => 4,
                _ when subLine.Equals("Formal definition", StringComparison.OrdinalIgnoreCase) => 4,
                _ when subLine.Equals("Classic definition", StringComparison.OrdinalIgnoreCase) => 4,
                _ when subLine.Equals("Definition", StringComparison.OrdinalIgnoreCase) => 4,
                _ when subLine.Contains("Axiomatic", StringComparison.OrdinalIgnoreCase) => 3,
                _ when subLine.Contains("definition", StringComparison.OrdinalIgnoreCase) => 2,
                _ => 0
            };

            if (score > bestChildScore)
            {
                bestChildScore = score;
                bestChildIdx = i;
            }
        }

        if (bestChildIdx >= 0 && (defSectionBlocks.Paragraphs.Count == 0 || bestChildScore >= 3))
        {
            var subHtml = WikipediaHtmlParser.ExtractSectionHtml(
                page.HtmlContent,
                page.Sections,
                bestChildIdx,
                includeSubsections: false);
            var subBlocks = WikipediaHtmlParser.ParseBlocks(subHtml);
            if (subBlocks.Paragraphs.Count > 0)
            {
                return subBlocks;
            }
        }

        return defSectionBlocks;
    }

    private static int FindDefinitionSectionIndex(IReadOnlyList<WikipediaSection> sections)
    {
        for (var i = 0; i < sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sections[i].Line));
            if (line.Equals("Definition", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("Formal definition", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("Formal definitions", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("Technical definition", StringComparison.OrdinalIgnoreCase) ||
                line.Equals("Classic definition", StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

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

    private static (string Plain, string Markdown, List<string> Links) ExtractInformalDefinition(
        WikipediaPageContent page,
        WikipediaHtmlParser.SectionBlocks leadBlocks)
    {
        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (InformalSectionHeadingRegex().IsMatch(line))
            {
                var html = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
                var blocks = WikipediaHtmlParser.ParseBlocks(html);
                if (blocks.Paragraphs.Count > 0)
                {
                    var p = blocks.Paragraphs[0];
                    return (p.PlainText, p.MarkdownText, [.. p.LinkedPageTitles]);
                }
            }
        }

        if (leadBlocks.Paragraphs.Count > 0)
        {
            var leadPara = leadBlocks.Paragraphs.FirstOrDefault(p => !IsMetaNotationNote(p.PlainText)) ?? leadBlocks.Paragraphs[0];
            return (leadPara.PlainText, leadPara.MarkdownText, [.. leadPara.LinkedPageTitles]);
        }

        return (string.Empty, string.Empty, []);
    }

    private static (string Plain, string Markdown, List<string> Links) ExtractFormalDefinition(
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks,
        WikipediaHtmlParser.SectionBlocks leadBlocks,
        TermKind kind)
    {
        var candidateParagraphs = new List<WikipediaHtmlParser.ExtractedText>();

        if (defSectionBlocks is not null && defSectionBlocks.Paragraphs.Count > 0)
        {
            foreach (var p in defSectionBlocks.Paragraphs)
            {
                if (IsMetaNotationNote(p.PlainText) && defSectionBlocks.Paragraphs.Count > 1)
                {
                    continue;
                }

                candidateParagraphs.Add(p);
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
        else if (kind != TermKind.InformalObject && leadBlocks.Paragraphs.Count > 0)
        {
            var lead = leadBlocks.Paragraphs.FirstOrDefault(p => !IsMetaNotationNote(p.PlainText)) ?? leadBlocks.Paragraphs[0];
            if (FormalDefinitionLeadRegex().IsMatch(lead.PlainText))
            {
                candidateParagraphs.Add(lead);
            }
        }

        if (candidateParagraphs.Count == 0)
        {
            return (string.Empty, string.Empty, []);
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

        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (AxiomSectionHeadingRegex().IsMatch(line) &&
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

        if (extractedItems.Count == 0 && defSectionBlocks is not null)
        {
            extractedItems.AddRange(ExtractCuedItems(defSectionBlocks, AxiomCueRegex(), includeTables: true));
        }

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

        if (extractedItems.Count == 0 && defSectionBlocks is not null)
        {
            extractedItems.AddRange(ExtractOperationItemsFromBlocks(defSectionBlocks));
        }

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

        for (var i = 0; i < blocks.OrderedBlocks.Count; i++)
        {
            var blk = blocks.OrderedBlocks[i];
            if (blk.Kind is WikipediaHtmlParser.BlockKind.UnorderedList or
                WikipediaHtmlParser.BlockKind.OrderedList or
                WikipediaHtmlParser.BlockKind.DefinitionList)
            {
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
        if (blocks.DefinitionItems.Count > 0) return [.. blocks.DefinitionItems];
        if (blocks.ListItems.Count > 0) return [.. blocks.ListItems];
        if (blocks.TableRows.Count > 0) return [.. blocks.TableRows];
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

        var gloss = WikipediaHtmlParser.ExtractShortDescription(page.HtmlContent);
        if (!string.IsNullOrWhiteSpace(gloss))
        {
            return (gloss, false);
        }

        var fullLead = string.Join("\n\n", leadBlocks.Paragraphs.Select(p => p.PlainText));
        return (fullLead, true);
    }

    private static List<WikipediaHtmlParser.ExtractedText> SplitSentences(
        string plain,
        string markdown,
        IReadOnlyList<string> links)
    {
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

    [GeneratedRegex(@"\b(History|Motivation|Background|Etymology|Informal|Overview|Notation|Examples?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NonFormalSubsectionHeadingRegex();

    [GeneratedRegex(@"^(Informal\s+definition|Informal\s+overview|Motivation(\s+of.*)?|Intuitive\s+definition)$", RegexOptions.IgnoreCase)]
    private static partial Regex InformalSectionHeadingRegex();

    [GeneratedRegex(@"\b(is defined as|is the set\b|is a set\b|is an ordered pair|is a polynomial equation|is a relation of the form|is a binary (relation|operation|function)|is a number that can be expressed as|is called a .* if\b|consisting of all points|is a part of a straight line|is a locally ringed space|is a coordinate system that specifies|is formed by two|is a Euclidean space of dimension|states that\b|is a proof (by|of)|is a statement that has been proven|is a function\b|is a mapping\b|is the number zero)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FormalDefinitionLeadRegex();

    [GeneratedRegex(@"\b(Axioms?|Axiomatic|Postulates?|Formulation|Peano axioms)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AxiomSectionHeadingRegex();

    [GeneratedRegex(@"\b(axioms?|postulates?|conditions?|requirements?)\b.*\b(satisfied|satisfy|obey|hold|following|below|listed|formulated|are:)\b|\b(following|these)\b.*\b(axioms?|postulates?|conditions?|requirements?)\b", RegexOptions.IgnoreCase)]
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
