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
        var primaryDefSection = ExtractPrimaryDefinitionSection(page);
        var defSectionBlocks = primaryDefSection?.Blocks;

        var (informalDef, mdInformalDef, informalLinks) = ExtractInformalDefinition(page, leadBlocks);
        var (axioms, mdAxioms, axiomLinks, axiomSectionIdx) = ExtractAxioms(page, defSectionBlocks, leadBlocks, kind);
        var (formalDef, mdFormalDef, formalLinks) = ExtractFormalDefinition(defSectionBlocks, leadBlocks, kind, axioms);
        var (operations, mdOperations, opLinks) = ExtractOperations(page, defSectionBlocks, leadBlocks, axioms);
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

        var definitions = ExtractAllDefinitions(
            page,
            primaryDefSection,
            axiomSectionIdx,
            informalDef,
            mdInformalDef,
            formalDef,
            mdFormalDef,
            axioms,
            mdAxioms,
            kind);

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
            classificationSource: classificationSource,
            definitions: definitions,
            wikidataQid: page.WikidataQid);
    }

    /// <summary>
    /// Reconstructs a <see cref="MathsTerm"/> deterministically from pre-parsed DOM blocks
    /// identified by <paramref name="selection"/>, guaranteeing zero hallucinated prose or hyperlinks.
    /// </summary>
    public MathsTerm ExtractFromSelection(
        WikipediaPageContent page,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        PageContentSelection selection,
        IReadOnlyList<string>? areas = null,
        DateTimeOffset? scrapedAtUtc = null,
        TermKind kind = TermKind.DefinedObject,
        double classificationConfidence = 1.0,
        string classificationSource = "Heuristic")
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(selection);

        if (!selection.HasAnySelection || blocks.Count == 0)
        {
            return Extract(page, areas, scrapedAtUtc, kind, classificationConfidence, classificationSource);
        }

        var blockMap = blocks.ToDictionary(b => b.BlockId);
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);

        var (informalDef, mdInformalDef, informalLinks) = RenderSelectedParagraphBlocks(selection.InformalBlockIds, blockMap);
        var (formalDef, mdFormalDef, formalLinks) = RenderSelectedParagraphBlocks(selection.FormalBlockIds, blockMap);
        var (axioms, mdAxioms, axiomLinks) = RenderSelectedItemBlocks(selection.AxiomBlockIds, blockMap, excludePlainSet: null);
        var axiomSet = new HashSet<string>(axioms, StringComparer.OrdinalIgnoreCase);
        var (operations, mdOperations, opLinks) = RenderSelectedItemBlocks(selection.OperationBlockIds, blockMap, axiomSet);

        if (string.IsNullOrWhiteSpace(informalDef) && string.IsNullOrWhiteSpace(formalDef))
        {
            return Extract(page, areas, scrapedAtUtc, kind, classificationConfidence, classificationSource);
        }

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

        var (glossOrLead, isFallbackToLead) = ExtractGlossOrLead(page, leadBlocks);
        var tocMarkdown = BuildTableOfContentsMarkdown(page.Sections);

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

        var primaryDefSection = ExtractPrimaryDefinitionSection(page);
        var definitions = ExtractAllDefinitions(
            page,
            primaryDefSection,
            axiomSectionIdx: -1,
            informalDef,
            mdInformalDef,
            formalDef,
            mdFormalDef,
            axioms,
            mdAxioms,
            kind);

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
            classificationSource: classificationSource,
            definitions: definitions,
            wikidataQid: page.WikidataQid);
    }

    private static (string Plain, string Markdown, List<string> Links) RenderSelectedParagraphBlocks(
        IReadOnlyList<int> blockIds,
        Dictionary<int, WikipediaHtmlParser.DocumentBlock> blockMap)
    {
        var plainParts = new List<string>();
        var mdParts = new List<string>();
        var links = new List<string>();
        var seenLinks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var id in blockIds)
        {
            if (!blockMap.TryGetValue(id, out var blk) || blk.Items.Count == 0)
            {
                continue;
            }

            if (blk.Kind is WikipediaHtmlParser.BlockKind.UnorderedList or WikipediaHtmlParser.BlockKind.OrderedList)
            {
                plainParts.Add(string.Join("\n", blk.Items.Select(item => $"- {item.PlainText}")));
                mdParts.Add(string.Join("\n", blk.Items.Select(item => $"- {item.MarkdownText}")));
            }
            else
            {
                foreach (var item in blk.Items)
                {
                    if (!string.IsNullOrWhiteSpace(item.PlainText))
                    {
                        plainParts.Add(item.PlainText);
                        mdParts.Add(item.MarkdownText);
                    }
                }
            }

            foreach (var link in blk.Items.SelectMany(i => i.LinkedPageTitles))
            {
                if (seenLinks.Add(link))
                {
                    links.Add(link);
                }
            }
        }

        return (string.Join("\n\n", plainParts), string.Join("\n\n", mdParts), links);
    }

    private static (IReadOnlyList<string> Plain, IReadOnlyList<string> Markdown, List<string> Links) RenderSelectedItemBlocks(
        IReadOnlyList<int> blockIds,
        Dictionary<int, WikipediaHtmlParser.DocumentBlock> blockMap,
        HashSet<string>? excludePlainSet)
    {
        var items = new List<WikipediaHtmlParser.ExtractedText>();
        foreach (var id in blockIds)
        {
            if (!blockMap.TryGetValue(id, out var blk))
            {
                continue;
            }

            foreach (var item in blk.Items)
            {
                if (excludePlainSet is not null && excludePlainSet.Contains(item.PlainText))
                {
                    continue;
                }

                items.Add(item);
            }
        }

        return FinalizeItemList(items);
    }

    public bool HasDefiningAxioms(WikipediaPageContent page)
    {
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var defBlocks = ExtractPrimaryDefinitionSection(page)?.Blocks;

        var (axioms, _, _, _) = ExtractAxioms(page, defBlocks, leadBlocks);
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
        var defBlocks = ExtractPrimaryDefinitionSection(page)?.Blocks;

        var (formal, _, _) = ExtractFormalDefinition(defBlocks, leadBlocks, TermKind.DefinedObject, []);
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

    private sealed record PrimaryDefinitionSection(
        WikipediaHtmlParser.SectionBlocks Blocks,
        int SectionIndex,
        int ParentSectionIndex,
        string SectionName);

    private static PrimaryDefinitionSection? ExtractPrimaryDefinitionSection(WikipediaPageContent page)
    {
        var definitionSectionIdx = FindDefinitionSectionIndex(page.Sections);
        if (definitionSectionIdx < 0)
        {
            return null;
        }

        var parentLine = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[definitionSectionIdx].Line));
        var defHtml = WikipediaHtmlParser.ExtractSectionHtml(
            page.HtmlContent,
            page.Sections,
            definitionSectionIdx,
            includeSubsections: false);
        var defSectionBlocks = WikipediaHtmlParser.ParseBlocks(defHtml);

        var parentLevel = page.Sections[definitionSectionIdx].TocLevel;
        var parentIsMetaIntro = defSectionBlocks.Paragraphs.Count > 0 &&
            defSectionBlocks.Paragraphs.All(p => IsMetaDefinitionIntro(p.PlainText));

        var bestChildIdx = -1;
        var bestChildScore = -1;
        var bestChildLine = string.Empty;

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
                _ when subLine.Equals("Definition via open sets", StringComparison.OrdinalIgnoreCase) => 4,
                _ when subLine.Equals("Definition", StringComparison.OrdinalIgnoreCase) => 4,
                _ when subLine.Contains("Axiomatic", StringComparison.OrdinalIgnoreCase) => 3,
                _ when subLine.Contains("Set-theoretic definition", StringComparison.OrdinalIgnoreCase) => 3,
                _ when subLine.Contains("definition", StringComparison.OrdinalIgnoreCase) => 2,
                _ when subLine.Contains("axioms", StringComparison.OrdinalIgnoreCase) => 2,
                _ when parentIsMetaIntro => 1,
                _ => 0
            };

            if (score > bestChildScore)
            {
                bestChildScore = score;
                bestChildIdx = i;
                bestChildLine = subLine;
            }
        }

        if (bestChildIdx >= 0 && (defSectionBlocks.Paragraphs.Count == 0 || bestChildScore >= 3 || (parentIsMetaIntro && bestChildScore >= 1)))
        {
            var subHtml = WikipediaHtmlParser.ExtractSectionHtml(
                page.HtmlContent,
                page.Sections,
                bestChildIdx,
                includeSubsections: false);
            var subBlocks = WikipediaHtmlParser.ParseBlocks(subHtml);
            if (subBlocks.Paragraphs.Count > 0)
            {
                return new PrimaryDefinitionSection(subBlocks, bestChildIdx, definitionSectionIdx, bestChildLine);
            }
        }

        return new PrimaryDefinitionSection(defSectionBlocks, definitionSectionIdx, definitionSectionIdx, parentLine);
    }

    public static DefinitionKind ClassifyDefinitionKind(
        string? sectionHeading,
        string plainText,
        IReadOnlyList<string> axioms,
        TermKind termKind = TermKind.DefinedObject)
    {
        var heading = sectionHeading ?? string.Empty;

        if (UniversalPropertyRegex().IsMatch(heading) || UniversalPropertyRegex().IsMatch(plainText))
        {
            return DefinitionKind.ByUniversalProperty;
        }

        if (RecursiveDefinitionRegex().IsMatch(heading) || RecursiveDefinitionRegex().IsMatch(plainText))
        {
            return DefinitionKind.ByRecursion;
        }

        if (ConstructionHeadingRegex().IsMatch(heading) || ConstructionTextRegex().IsMatch(plainText))
        {
            return DefinitionKind.ByConstruction;
        }

        if (EquivalentDefinitionHeadingRegex().IsMatch(heading))
        {
            return DefinitionKind.ByEquivalence;
        }

        if (axioms.Count > 0 || AxiomSectionHeadingRegex().IsMatch(heading) ||
            heading.Contains("open sets", StringComparison.OrdinalIgnoreCase) ||
            heading.Contains("completeness", StringComparison.OrdinalIgnoreCase))
        {
            return DefinitionKind.ByAxiomatisation;
        }

        if (termKind == TermKind.Theorem)
        {
            return DefinitionKind.FormalStatement;
        }

        if (PropertyDefinitionTextRegex().IsMatch(plainText))
        {
            return DefinitionKind.ByProperty;
        }

        return DefinitionKind.Other;
    }

    private static IReadOnlyList<MathsDefinition> ExtractAllDefinitions(
        WikipediaPageContent page,
        PrimaryDefinitionSection? primaryDefSection,
        int axiomSectionIdx,
        string informalDef,
        string mdInformalDef,
        string formalDef,
        string mdFormalDef,
        IReadOnlyList<string> primaryAxioms,
        IReadOnlyList<string> primaryMdAxioms,
        TermKind termKind)
    {
        var results = new List<MathsDefinition>();
        var seenPlain = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(MathsDefinition def)
        {
            if (string.IsNullOrWhiteSpace(def.PlainText) && def.Axioms.Count == 0)
            {
                return;
            }

            var dedupeKey = !string.IsNullOrWhiteSpace(def.PlainText)
                ? def.PlainText
                : string.Join("\n", def.Axioms);
            if (seenPlain.Add(dedupeKey))
            {
                results.Add(def);
            }
        }

        if (!string.IsNullOrWhiteSpace(informalDef))
        {
            TryAdd(new MathsDefinition(
                Kind: DefinitionKind.Informal,
                Label: "Informal definition",
                PlainText: informalDef,
                MarkdownText: mdInformalDef,
                Axioms: [],
                MarkdownAxioms: [],
                SourceSection: "Lead"));
        }

        var primarySectionName = primaryDefSection?.SectionName;
        var primarySectionIdx = primaryDefSection?.SectionIndex ?? -1;
        var primaryParentIdx = primaryDefSection?.ParentSectionIndex ?? -1;

        // Only attach primary axioms to the primary definition if they came from the same section (not a separate section like Peano axioms)
        var axiomsBelongToPrimary = axiomSectionIdx < 0 || axiomSectionIdx == primarySectionIdx;
        IReadOnlyList<string> attachedAxioms = axiomsBelongToPrimary ? primaryAxioms : [];
        IReadOnlyList<string> attachedMdAxioms = axiomsBelongToPrimary ? primaryMdAxioms : [];

        if (!string.IsNullOrWhiteSpace(formalDef))
        {
            var formalKind = ClassifyDefinitionKind(primarySectionName, formalDef, attachedAxioms, termKind);
            TryAdd(new MathsDefinition(
                Kind: formalKind,
                Label: primarySectionName ?? (termKind == TermKind.Theorem ? "Statement" : "Primary definition"),
                PlainText: formalDef,
                MarkdownText: mdFormalDef,
                Axioms: attachedAxioms,
                MarkdownAxioms: attachedMdAxioms,
                SourceSection: primarySectionName ?? "Lead"));
        }
        else if (primaryAxioms.Count > 0 && axiomsBelongToPrimary)
        {
            var axiomHeading = axiomSectionIdx >= 0
                ? WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[axiomSectionIdx].Line))
                : "Axioms";
            TryAdd(new MathsDefinition(
                Kind: DefinitionKind.ByAxiomatisation,
                Label: axiomHeading,
                PlainText: string.Join("\n", primaryAxioms.Select(a => $"- {a}")),
                MarkdownText: primaryMdAxioms.Count > 0
                    ? string.Join("\n", primaryMdAxioms.Select(a => $"- {a}"))
                    : string.Join("\n", primaryAxioms.Select(a => $"- {a}")),
                Axioms: primaryAxioms,
                MarkdownAxioms: primaryMdAxioms,
                SourceSection: axiomHeading));
        }

        // Collect additional distinct definitions from definition/construction/axiomatic/alternative subsections
        var emptyLead = new WikipediaHtmlParser.SectionBlocks([], [], [], [], []);
        for (var i = 0; i < page.Sections.Count; i++)
        {
            if (i == primarySectionIdx || i == primaryParentIdx)
            {
                continue;
            }

            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (string.IsNullOrWhiteSpace(line) ||
                NonFormalSubsectionHeadingRegex().IsMatch(line) ||
                !IsAdditionalDefinitionSectionHeading(line, page.Title))
            {
                continue;
            }

            var secHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
            var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);
            if (blocks.OrderedBlocks.Count == 0)
            {
                continue;
            }

            if (blocks.Paragraphs.Count > 0 &&
                blocks.Paragraphs.All(p => IsMetaDefinitionIntro(p.PlainText) || IsHistoricalProseParagraph(p.PlainText)))
            {
                continue;
            }

            var secAxiomItems = termKind == TermKind.Theorem
                ? []
                : AxiomSectionHeadingRegex().IsMatch(line)
                    ? ExtractStructuredListOrTable(blocks)
                    : ExtractCuedItems(blocks, AxiomCueRegex(), includeTables: true);
            var (secAxioms, secMdAxioms, _) = FinalizeItemList(secAxiomItems);
            var (secPlain, secMd, _) = ExtractFormalDefinition(blocks, emptyLead, termKind, secAxioms);

            if (IsHistoricalProseParagraph(secPlain) && secAxioms.Count == 0)
            {
                continue;
            }

            if (string.IsNullOrWhiteSpace(secPlain) && secAxioms.Count == 0)
            {
                continue;
            }

            var defKind = ClassifyDefinitionKind(line, secPlain, secAxioms, termKind);
            TryAdd(new MathsDefinition(
                Kind: defKind,
                Label: line,
                PlainText: secPlain,
                MarkdownText: secMd,
                Axioms: secAxioms,
                MarkdownAxioms: secMdAxioms,
                SourceSection: line));
        }

        return results;
    }

    private static bool IsAdditionalDefinitionSectionHeading(string heading, string pageTitle)
    {
        if (ExcludedDefinitionHeadingRegex().IsMatch(heading))
        {
            return false;
        }

        // Do not treat an incidental discussion of "Axiom of choice" on another article (e.g. Set) as a definition of that article
        if (heading.Equals("Axiom of choice", StringComparison.OrdinalIgnoreCase) &&
            !pageTitle.Equals("Axiom of choice", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return heading.Contains("definition", StringComparison.OrdinalIgnoreCase) ||
               SingularConstructionHeadingRegex().IsMatch(heading) ||
               heading.Contains("equivalence classes", StringComparison.OrdinalIgnoreCase) ||
               heading.Contains("dedekind", StringComparison.OrdinalIgnoreCase) ||
               heading.Contains("cauchy", StringComparison.OrdinalIgnoreCase) ||
               heading.Contains("universal property", StringComparison.OrdinalIgnoreCase) ||
               AxiomSectionHeadingRegex().IsMatch(heading);
    }

    private static bool IsHistoricalProseParagraph(string text) =>
        !string.IsNullOrWhiteSpace(text) &&
        (text.StartsWith("In 19th century", StringComparison.OrdinalIgnoreCase) ||
         text.StartsWith("In the 19th century", StringComparison.OrdinalIgnoreCase) ||
         text.StartsWith("In the 18th century", StringComparison.OrdinalIgnoreCase) ||
         text.StartsWith("In the 20th century", StringComparison.OrdinalIgnoreCase) ||
         text.StartsWith("Historically,", StringComparison.OrdinalIgnoreCase) ||
         text.StartsWith("The history of", StringComparison.OrdinalIgnoreCase));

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

        for (var i = 0; i < sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sections[i].Line));
            if ((line.EndsWith(" definition", StringComparison.OrdinalIgnoreCase) ||
                 line.EndsWith(" definitions", StringComparison.OrdinalIgnoreCase)) &&
                !NonFormalSubsectionHeadingRegex().IsMatch(line) &&
                !AlternateDefinitionHeadingRegex().IsMatch(line) &&
                !ExcludedDefinitionHeadingRegex().IsMatch(line))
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
        TermKind kind,
        IReadOnlyList<string> extractedAxioms)
    {
        var candidateParts = new List<WikipediaHtmlParser.ExtractedText>();
        var axiomSet = new HashSet<string>(extractedAxioms, StringComparer.OrdinalIgnoreCase);

        if (defSectionBlocks is not null && defSectionBlocks.OrderedBlocks.Count > 0)
        {
            for (var i = 0; i < defSectionBlocks.OrderedBlocks.Count; i++)
            {
                var blk = defSectionBlocks.OrderedBlocks[i];
                if (blk.Kind is not (WikipediaHtmlParser.BlockKind.Paragraph or WikipediaHtmlParser.BlockKind.Blockquote))
                {
                    continue;
                }

                var p = blk.Items[0];
                if (IsMetaNotationNote(p.PlainText) && defSectionBlocks.Paragraphs.Count > 1)
                {
                    continue;
                }

                candidateParts.Add(p);

                // When a definition paragraph ends with ':', attach the immediately following formula or defining list
                // unless those items are already stored as standalone axioms and the intro paragraph stands on its own.
                if (p.PlainText.TrimEnd().EndsWith(':') && i + 1 < defSectionBlocks.OrderedBlocks.Count)
                {
                    var next = defSectionBlocks.OrderedBlocks[i + 1];
                    if (next.Kind is WikipediaHtmlParser.BlockKind.MathBlock or WikipediaHtmlParser.BlockKind.DefinitionList)
                    {
                        foreach (var item in next.Items)
                        {
                            if (!axiomSet.Contains(item.PlainText))
                            {
                                candidateParts.Add(item);
                            }
                        }

                        break;
                    }

                    if (next.Kind is WikipediaHtmlParser.BlockKind.UnorderedList or WikipediaHtmlParser.BlockKind.OrderedList)
                    {
                        var allInAxioms = next.Items.Count > 0 && next.Items.All(item => axiomSet.Contains(item.PlainText));
                        if (!allInAxioms || p.PlainText.Length < 80)
                        {
                            var plainBullets = string.Join("\n", next.Items.Select(item => $"- {item.PlainText}"));
                            var mdBullets = string.Join("\n", next.Items.Select(item => $"- {item.MarkdownText}"));
                            var bulletLinks = next.Items.SelectMany(item => item.LinkedPageTitles).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                            candidateParts.Add(new WikipediaHtmlParser.ExtractedText(plainBullets, mdBullets, bulletLinks, next.Items.Any(x => x.HasWikiLinks)));
                        }

                        break;
                    }
                }

                if (candidateParts.Count >= 1 && p.PlainText.Length >= 80)
                {
                    break;
                }

                if (candidateParts.Count >= 2)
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
                candidateParts.Add(lead);
            }
        }

        if (candidateParts.Count == 0)
        {
            return (string.Empty, string.Empty, []);
        }

        var plain = string.Join("\n\n", candidateParts.Select(p => p.PlainText));
        var md = string.Join("\n\n", candidateParts.Select(p => p.MarkdownText));
        var links = candidateParts
            .SelectMany(p => p.LinkedPageTitles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (plain, md, links);
    }

    private static bool IsMetaNotationNote(string text) =>
        text.StartsWith("In this article", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Throughout this article", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Not to be confused with", StringComparison.OrdinalIgnoreCase);

    private static bool IsMetaDefinitionIntro(string text) =>
        text.StartsWith("Formal definitions take", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("There are several ways to define", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("There are several related notions", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("There are many equivalent ways to define", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("There are many ways of formally defining", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("There are two main ways", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("Several equivalent definitions", StringComparison.OrdinalIgnoreCase) ||
        text.StartsWith("The above definition", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("there are several equivalent definitions", StringComparison.OrdinalIgnoreCase) ||
        text.Contains("can be defined in several equivalent ways", StringComparison.OrdinalIgnoreCase);

    private static (IReadOnlyList<string> Plain, IReadOnlyList<string> Markdown, List<string> Links, int SourceSectionIndex) ExtractAxioms(
        WikipediaPageContent page,
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks,
        WikipediaHtmlParser.SectionBlocks leadBlocks,
        TermKind termKind = TermKind.AxiomatisedStructure)
    {
        if (termKind == TermKind.Theorem)
        {
            return ([], [], [], -1);
        }

        var extractedItems = new List<WikipediaHtmlParser.ExtractedText>();
        var sourceSectionIdx = -1;

        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (AxiomSectionHeadingRegex().IsMatch(line) &&
                !ExcludedDefinitionHeadingRegex().IsMatch(line) &&
                !(line.Contains("axiomatic set theory", StringComparison.OrdinalIgnoreCase) &&
                  !page.Title.Contains("set theory", StringComparison.OrdinalIgnoreCase) &&
                  !page.Title.Equals("Set (mathematics)", StringComparison.OrdinalIgnoreCase)))
            {
                var secHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
                var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);
                var found = ExtractStructuredListOrTable(blocks);
                if (found.Count > 0)
                {
                    extractedItems.AddRange(found);
                    sourceSectionIdx = i;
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

        var (plain, md, links) = FinalizeItemList(extractedItems);
        return (plain, md, links, sourceSectionIdx);
    }

    private static (IReadOnlyList<string> Plain, IReadOnlyList<string> Markdown, List<string> Links) ExtractOperations(
        WikipediaPageContent page,
        WikipediaHtmlParser.SectionBlocks? defSectionBlocks,
        WikipediaHtmlParser.SectionBlocks leadBlocks,
        IReadOnlyList<string> extractedAxioms)
    {
        var extractedItems = new List<WikipediaHtmlParser.ExtractedText>();
        var axiomSet = new HashSet<string>(extractedAxioms, StringComparer.OrdinalIgnoreCase);

        for (var i = 0; i < page.Sections.Count; i++)
        {
            var line = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(page.Sections[i].Line));
            if (OperationHeadingRegex().IsMatch(line))
            {
                var secHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
                var blocks = WikipediaHtmlParser.ParseBlocks(secHtml);
                var found = ExtractStructuredListOrTable(blocks)
                    .Where(item => !axiomSet.Contains(item.PlainText))
                    .ToList();
                if (found.Count > 0)
                {
                    extractedItems.AddRange(found);
                    break;
                }

                // When an Operations section splits individual operations into child subsections (e.g., Set > Basic operations > Union, Intersection)
                var childOps = ExtractOperationSubsections(page, i);
                if (childOps.Count > 0)
                {
                    extractedItems.AddRange(childOps);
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
            extractedItems.AddRange(ExtractOperationItemsFromBlocks(defSectionBlocks, axiomSet));
        }

        if (extractedItems.Count == 0)
        {
            extractedItems.AddRange(ExtractOperationItemsFromBlocks(leadBlocks, axiomSet));
        }

        return FinalizeItemList(extractedItems);
    }

    private static List<WikipediaHtmlParser.ExtractedText> ExtractOperationSubsections(
        WikipediaPageContent page,
        int parentSectionIdx)
    {
        var results = new List<WikipediaHtmlParser.ExtractedText>();
        var parentLevel = page.Sections[parentSectionIdx].TocLevel;

        for (var i = parentSectionIdx + 1; i < page.Sections.Count; i++)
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

            var subTitle = WikipediaHtmlParser.CleanPlainText(WikipediaHtmlParser.StripTags(sub.Line));
            if (string.IsNullOrWhiteSpace(subTitle) || NonFormalSubsectionHeadingRegex().IsMatch(subTitle))
            {
                continue;
            }

            var subHtml = WikipediaHtmlParser.ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
            var subBlocks = WikipediaHtmlParser.ParseBlocks(subHtml);
            if (subBlocks.Paragraphs.Count == 0)
            {
                continue;
            }

            var firstPara = subBlocks.Paragraphs[0];
            results.Add(new WikipediaHtmlParser.ExtractedText(
                $"{subTitle}: {firstPara.PlainText}",
                $"**{subTitle}**: {firstPara.MarkdownText}",
                firstPara.LinkedPageTitles,
                firstPara.HasWikiLinks));
        }

        return results;
    }

    private static List<WikipediaHtmlParser.ExtractedText> ExtractOperationItemsFromBlocks(
        WikipediaHtmlParser.SectionBlocks blocks,
        HashSet<string> axiomSet)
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
                    if (axiomSet.Contains(item.PlainText) || AxiomConditionItemRegex().IsMatch(item.PlainText))
                    {
                        continue;
                    }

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
                if (!axiomSet.Contains(s.PlainText) && InlineOperationSentenceRegex().IsMatch(s.PlainText))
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
            if (!cueRegex.IsMatch(paraText) || DisjunctiveConditionCueRegex().IsMatch(paraText))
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
                else if (candidate.Count > 0 &&
                         candidate[^1].PlainText.EndsWith(':') &&
                         next.Kind is WikipediaHtmlParser.BlockKind.Paragraph or WikipediaHtmlParser.BlockKind.MathBlock &&
                         next.Items.Count > 0)
                {
                    var prev = candidate[^1];
                    var body = next.Items[0];
                    var mergedLinks = prev.LinkedPageTitles.Concat(body.LinkedPageTitles).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    candidate[^1] = new WikipediaHtmlParser.ExtractedText(
                        $"{prev.PlainText} {body.PlainText}",
                        $"{prev.MarkdownText} {body.MarkdownText}",
                        mergedLinks,
                        prev.HasWikiLinks || body.HasWikiLinks);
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

        // Merge standalone lowercase quantifier continuations (e.g. "for all x in g.") onto the preceding axiom item
        var merged = new List<WikipediaHtmlParser.ExtractedText>(items.Count);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.PlainText))
            {
                continue;
            }

            if (merged.Count > 0 && IsLowercaseQuantifierContinuation(item.PlainText))
            {
                var prev = merged[^1];
                var linksCombined = prev.LinkedPageTitles.Concat(item.LinkedPageTitles)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                merged[^1] = new WikipediaHtmlParser.ExtractedText(
                    $"{prev.PlainText} {item.PlainText}",
                    $"{prev.MarkdownText} {item.MarkdownText}",
                    linksCombined,
                    prev.HasWikiLinks || item.HasWikiLinks);
            }
            else
            {
                merged.Add(item);
            }
        }

        var plain = merged.Select(i => i.PlainText).Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        var hasAnyLinks = merged.Any(i => i.HasWikiLinks);
        var markdown = hasAnyLinks
            ? merged.Select(i => i.MarkdownText).Where(s => !string.IsNullOrWhiteSpace(s)).ToList()
            : [];
        var links = merged.SelectMany(i => i.LinkedPageTitles)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (plain, markdown, links);
    }

    private static bool IsLowercaseQuantifierContinuation(string text) =>
        text.StartsWith("for all ", StringComparison.Ordinal) ||
        text.StartsWith("for every ", StringComparison.Ordinal) ||
        text.StartsWith("for any ", StringComparison.Ordinal) ||
        text.StartsWith("where ", StringComparison.Ordinal);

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

    [GeneratedRegex(@"^(Informal\s+definition|Intuitive\s+definition)$", RegexOptions.IgnoreCase)]
    private static partial Regex InformalSectionHeadingRegex();

    [GeneratedRegex(@"\b(is defined as|is the set\b|is a set\b|is an ordered pair|is a pair of (fields|sets|numbers)|is a polynomial equation|is a differential equation\b|is an? equation (of the form|that may be put in the form)|is (said to be )?(a )?(differentiable|continuous|integrable|analytic|invertible|measurable|convex|compact|connected|countable|uncountable|dense|complete|bounded|open|closed|algebraically closed|injective|surjective|bijective|orthogonal|symmetric)\b[^.]{0,30}\bif\b|is a (group|ring|field|space|graph|vector space|module|category|lattice|manifold|topological space|metric space|algebra|sequence|finite sequence|square|line segment|real number|complex number|positive real number)\b.*\b(whose|that|which|with|in which|for which|of|joining)\b|is the (positive |negative )?(real |rational |natural )?number (that|which|zero)|are all the (real |complex |rational )?numbers that\b|is the (additive|multiplicative) inverse of\b|is the opposite of a\b|are in the golden ratio if\b|is a generalization of\b|consists of a (nonempty |non-empty )?set\b|is a relation of the form|is a binary (relation|operation|function)|is a number that can be expressed as|is called a .* if\b|consisting of all points|is a part of a straight line|is a locally ringed space|is a coordinate system that specifies|is formed by two|is a Euclidean space of dimension|states that\b|is a proof (by|of)|is a statement that has been proven|is a function\b|is a mapping\b)\b", RegexOptions.IgnoreCase)]
    private static partial Regex FormalDefinitionLeadRegex();

    [GeneratedRegex(@"\b(Axioms?|Axiomatic|Postulates?|Formulation|Peano axioms)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AxiomSectionHeadingRegex();

    [GeneratedRegex(@"\b(axioms?|postulates?|conditions?|requirements?|properties)\b.*\b(satisfied|satisfy|satisfying|obey|obeying|hold|following|below|listed|formulated|are:)\b|\b(following|these)\b.*\b(axioms?|postulates?|conditions?|requirements?|properties)\b|\bsatisfying the following\b", RegexOptions.IgnoreCase)]
    private static partial Regex AxiomCueRegex();

    [GeneratedRegex(@"\b(any of the following|one of the following|equivalent conditions|equivalent definitions|equivalent statements)\b", RegexOptions.IgnoreCase)]
    private static partial Regex DisjunctiveConditionCueRegex();

    [GeneratedRegex(@"\b(is an? (abelian )?group under|form a group under|is a monoid under|distributes over|is distributive|is commutative|is associative|there exists an? (additive|multiplicative)?\s*(identity|inverse))\b", RegexOptions.IgnoreCase)]
    private static partial Regex AxiomConditionItemRegex();

    [GeneratedRegex(@"^((Basic|Elementary|Algebraic|Arithmetic|Set|Vector|Matrix|Group|Ring|Field)\s+)?Operations?$", RegexOptions.IgnoreCase)]
    private static partial Regex OperationHeadingRegex();

    [GeneratedRegex(@"\b(operations?|binary\s+operations?|binary\s+functions?|unary\s+operations?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationCueRegex();

    [GeneratedRegex(@"\b(binary\s+operation|binary\s+function|unary\s+operation|ternary\s+operation|scalar\s+multiplication|vector\s+addition|dot\s+product|cross\s+product|inner\s+product|outer\s+product)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationItemRegex();

    [GeneratedRegex(@"^(The\s+|A\s+)?(binary|unary|ternary)\s+(operation|function)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationDefinitionLeadRegex();

    [GeneratedRegex(@"\b(equipped\s+with|together\s+with|endowed\s+with|with\s+(a|two|three))\b.*\b(binary\s+operation|unary\s+operation|operation|addition|multiplication|scalar\s+multiplication|vector\s+addition)\b", RegexOptions.IgnoreCase)]
    private static partial Regex InlineOperationSentenceRegex();

    [GeneratedRegex(@"^(Alternative|Alternate|Equivalent|Informal)\s+(definitions?|characterizations?|overview)$", RegexOptions.IgnoreCase)]
    private static partial Regex AlternateDefinitionHeadingRegex();

    [GeneratedRegex(@"\b(universal property|unique up to unique isomorphism|initial object|terminal object)\b", RegexOptions.IgnoreCase)]
    private static partial Regex UniversalPropertyRegex();

    [GeneratedRegex(@"\b(recursive definition|inductive definition|defined recursively|defined inductively|base case)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RecursiveDefinitionRegex();

    [GeneratedRegex(@"\b(construction|set-theoretic|equivalence classes|dedekind cuts?|cauchy|von neumann|quotient ring)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ConstructionHeadingRegex();

    [GeneratedRegex(@"\b(constructed (as|from)|equivalence classes of|ordered pairs of|von Neumann|Dedekind cuts?|Cauchy sequences?|quotient ring)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ConstructionTextRegex();

    [GeneratedRegex(@"\b(alternative|alternate|equivalent|other definitions|via closed sets|via neighbourhoods|via neighborhoods|characterizations?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex EquivalentDefinitionHeadingRegex();

    [GeneratedRegex(@"\b(is defined as|is called .* if\b|is an? equation|is (a )?[a-z-]+ if\b|is formed by\b|is a generalization of\b|consists of a (nonempty |non-empty )?set\b|is an? (function|mapping|number|natural number|integer|set|space|vector space|inner product space|Euclidean space|group|ring|field|manifold|coordinate system|matrix|polynomial|sequence|finite sequence|series|graph|relation|object|shape|expression|rectangular array|curve|line|angle|point|subset|tuple|pair|triple|part of)\b.*\b(whose|that|which|with|consisting|of the form|in a|on a|over the|of dimension|of numbers|of lines|of sentences|bounded by)\b|is the (number zero|set of|collection of|graph of|one-dimensional)|consisting of all points|such that|satisfying|if and only if|\bIf\b.*\bthen:)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PropertyDefinitionTextRegex();

    [GeneratedRegex(@"\bconstruction\b(?!s\b)", RegexOptions.IgnoreCase)]
    private static partial Regex SingularConstructionHeadingRegex();

    [GeneratedRegex(@"\b(consequences?|relaxed|weakened|compass and straightedge|straightedge and compass|geometric construction|proof by construction|constructive proof|converse of|decomposition of|equational axioms|existential axioms|non-equational axioms|independence of|logical axioms|non-logical axioms)\b", RegexOptions.IgnoreCase)]
    private static partial Regex ExcludedDefinitionHeadingRegex();

    [GeneratedRegex(@"(?<=[.!?])\s+(?=[A-Z])")]
    private static partial Regex SentenceSplitRegex();
}
