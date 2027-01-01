using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using WikiMaths.Models;

namespace WikiMaths.Roles;

public static partial class WikipediaHtmlParser
{
    public sealed record ExtractedText(
        string PlainText,
        string MarkdownText,
        IReadOnlyList<string> LinkedPageTitles,
        bool HasWikiLinks);

    public sealed record SectionBlocks(
        IReadOnlyList<ExtractedText> Paragraphs,
        IReadOnlyList<ExtractedText> ListItems,
        IReadOnlyList<ExtractedText> DefinitionItems,
        IReadOnlyList<ExtractedText> TableRows,
        IReadOnlyList<BlockElement> OrderedBlocks);

    public enum BlockKind
    {
        Paragraph,
        UnorderedList,
        OrderedList,
        DefinitionList,
        Table,
        Blockquote,
        MathBlock
    }

    public sealed record BlockElement(
        BlockKind Kind,
        IReadOnlyList<ExtractedText> Items);

    public sealed record DocumentBlock(
        int BlockId,
        string SectionPath,
        BlockKind Kind,
        IReadOnlyList<ExtractedText> Items);

    public static string? ExtractShortDescription(string html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return null;
        }

        var match = ShortDescriptionRegex().Match(html);
        if (!match.Success)
        {
            return null;
        }

        var text = CleanPlainText(StripTags(match.Groups[1].Value));
        return string.IsNullOrWhiteSpace(text) ? null : text;
    }

    public static string ExtractLeadHtml(string html, IReadOnlyList<WikipediaSection> sections)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        var firstHeadingPos = -1;
        if (sections.Count > 0)
        {
            firstHeadingPos = FindSectionHeadingStart(html, sections[0].Anchor);
        }

        if (firstHeadingPos < 0)
        {
            var m = AnySectionHeadingRegex().Match(html);
            if (m.Success)
            {
                firstHeadingPos = m.Index;
            }
        }

        return firstHeadingPos >= 0 ? html[..firstHeadingPos] : html;
    }

    /// <summary>
    /// Extracts the HTML belonging to a specific section (from its heading up to the next heading
    /// of equal or higher level, or to the immediate next heading if <paramref name="includeSubsections"/> is false).
    /// </summary>
    public static string ExtractSectionHtml(
        string html,
        IReadOnlyList<WikipediaSection> sections,
        int sectionIndexInList,
        bool includeSubsections = true)
    {
        if (string.IsNullOrEmpty(html) || sectionIndexInList < 0 || sectionIndexInList >= sections.Count)
        {
            return string.Empty;
        }

        var target = sections[sectionIndexInList];
        var startPos = FindSectionHeadingStart(html, target.Anchor);
        if (startPos < 0)
        {
            return string.Empty;
        }

        // Advance past the heading element itself
        var contentStart = FindEndOfHeadingElement(html, startPos);

        var endPos = html.Length;
        for (var i = sectionIndexInList + 1; i < sections.Count; i++)
        {
            var next = sections[i];
            if (!includeSubsections || next.TocLevel <= target.TocLevel)
            {
                var nextPos = FindSectionHeadingStart(html, next.Anchor);
                if (nextPos >= contentStart)
                {
                    endPos = nextPos;
                    break;
                }
            }
        }

        return html[contentStart..endPos];
    }

    public static IReadOnlyList<string> ExtractHatnoteArticleTitles(string html)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match hatnote in HatnoteDivRegex().Matches(html))
        {
            var extracted = ConvertFragment(hatnote.Groups[1].Value);
            foreach (var title in extracted.LinkedPageTitles)
            {
                if (seen.Add(title))
                {
                    results.Add(title);
                }
            }
        }

        return results;
    }

    public static SectionBlocks ParseBlocks(string rawHtml)
    {
        var cleaned = RemoveNonContentElements(rawHtml);
        var paragraphs = new List<ExtractedText>();
        var listItems = new List<ExtractedText>();
        var definitionItems = new List<ExtractedText>();
        var tableRows = new List<ExtractedText>();
        var ordered = new List<BlockElement>();

        var pos = 0;
        while (pos < cleaned.Length)
        {
            var match = TopLevelBlockStartRegex().Match(cleaned, pos);
            if (!match.Success)
            {
                break;
            }

            var tagName = match.Groups[1].Value.ToLowerInvariant();
            var attrs = match.Groups[2].Value;
            var blockStart = match.Index;
            var innerStart = match.Index + match.Length;
            var blockEnd = FindMatchingClosingTag(cleaned, tagName, innerStart);
            if (blockEnd < 0)
            {
                pos = innerStart;
                continue;
            }

            var innerHtml = cleaned[innerStart..blockEnd];
            pos = blockEnd + tagName.Length + 3; // </tag>

            switch (tagName)
            {
                case "p":
                {
                    var text = ConvertFragment(innerHtml);
                    if (!string.IsNullOrWhiteSpace(text.PlainText))
                    {
                        paragraphs.Add(text);
                        ordered.Add(new BlockElement(BlockKind.Paragraph, [text]));
                    }
                    break;
                }
                case "ul":
                case "ol":
                {
                    var items = ExtractListItems(innerHtml);
                    if (items.Count > 0)
                    {
                        listItems.AddRange(items);
                        ordered.Add(new BlockElement(
                            tagName == "ol" ? BlockKind.OrderedList : BlockKind.UnorderedList,
                            items));
                    }
                    break;
                }
                case "dl":
                {
                    var items = ExtractDefinitionListItems(innerHtml);
                    if (items.Count > 0)
                    {
                        definitionItems.AddRange(items);
                        ordered.Add(new BlockElement(BlockKind.DefinitionList, items));
                    }
                    break;
                }
                case "table":
                {
                    // Skip infoboxes, navboxes, amboxes, sidebar tables; keep wikitable / math axiom tables
                    if (IsNonContentTable(attrs))
                    {
                        break;
                    }

                    var rows = ExtractTableRows(innerHtml);
                    if (rows.Count > 0)
                    {
                        tableRows.AddRange(rows);
                        ordered.Add(new BlockElement(BlockKind.Table, rows));
                    }
                    break;
                }
                case "blockquote":
                {
                    var text = ConvertFragment(innerHtml);
                    if (!string.IsNullOrWhiteSpace(text.PlainText))
                    {
                        paragraphs.Add(text);
                        ordered.Add(new BlockElement(BlockKind.Blockquote, [text]));
                    }
                    break;
                }
                case "math":
                {
                    var fullMathHtml = cleaned[blockStart..(blockEnd + "</math>".Length)];
                    if (MathMlRenderer.TryRender(fullMathHtml, out var rendered))
                    {
                        var md = rendered.IsBlock ? $"$${rendered.Latex}$$" : $"${rendered.Latex}$";
                        var extracted = new ExtractedText(rendered.PlainText, md, [], false);
                        ordered.Add(new BlockElement(BlockKind.MathBlock, [extracted]));
                    }
                    break;
                }
            }
        }

        return new SectionBlocks(paragraphs, listItems, definitionItems, tableRows, ordered);
    }

    public static IReadOnlyList<DocumentBlock> ParseDocumentBlocks(WikipediaPageContent page)
    {
        ArgumentNullException.ThrowIfNull(page);
        var result = new List<DocumentBlock>();
        var nextId = 0;

        var leadHtml = ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = ParseBlocks(leadHtml);
        foreach (var blk in leadBlocks.OrderedBlocks)
        {
            result.Add(new DocumentBlock(nextId++, "Lead", blk.Kind, blk.Items));
        }

        var pathStack = new List<(int Level, string Title)>();
        for (var i = 0; i < page.Sections.Count; i++)
        {
            var sec = page.Sections[i];
            var cleanLine = CleanPlainText(StripTags(sec.Line));
            while (pathStack.Count > 0 && pathStack[^1].Level >= sec.TocLevel)
            {
                pathStack.RemoveAt(pathStack.Count - 1);
            }

            pathStack.Add((sec.TocLevel, cleanLine));
            var sectionPath = string.Join(" > ", pathStack.Select(p => p.Title));

            var secHtml = ExtractSectionHtml(page.HtmlContent, page.Sections, i, includeSubsections: false);
            var blocks = ParseBlocks(secHtml);
            foreach (var blk in blocks.OrderedBlocks)
            {
                result.Add(new DocumentBlock(nextId++, sectionPath, blk.Kind, blk.Items));
            }
        }

        return result;
    }

    private readonly record struct ScriptPlaceholder(bool IsSup, string PlainInner, string MarkdownInner);

    /// <summary>
    /// Converts an inline HTML fragment into both plain text (readable ASCII/Unicode maths)
    /// and hyperlinked Markdown (LaTeX maths + `[text](https://en.wikipedia.org/wiki/...)`).
    /// </summary>
    public static ExtractedText ConvertFragment(string fragmentHtml)
    {
        if (string.IsNullOrWhiteSpace(fragmentHtml))
        {
            return new ExtractedText(string.Empty, string.Empty, [], false);
        }

        var cleaned = RemoveInlineNoise(fragmentHtml);
        var mathEntries = new List<MathMlRenderer.RenderedMath>();
        cleaned = ReplaceMathElementsWithPlaceholders(cleaned, mathEntries);

        var scriptEntries = new List<ScriptPlaceholder>();
        cleaned = ReplaceHtmlScriptsWithPlaceholders(cleaned, scriptEntries);

        var plainSb = new StringBuilder(cleaned.Length);
        var mdSb = new StringBuilder(cleaned.Length + 64);
        var linkedTitles = new List<string>();
        var seenLinks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasWikiLinks = false;

        var pos = 0;
        while (pos < cleaned.Length)
        {
            var linkMatch = AnchorTagRegex().Match(cleaned, pos);
            if (!linkMatch.Success)
            {
                var tailText = StripTags(cleaned[pos..]);
                plainSb.Append(tailText);
                mdSb.Append(tailText);
                break;
            }

            if (linkMatch.Index > pos)
            {
                var prefixText = StripTags(cleaned[pos..linkMatch.Index]);
                plainSb.Append(prefixText);
                mdSb.Append(prefixText);
            }

            var attrs = linkMatch.Groups[1].Value;
            var inner = linkMatch.Groups[2].Value;
            var linkText = CleanInlineSpacing(StripTags(inner));

            plainSb.Append(linkText);

            var href = ExtractAttribute(attrs, "href");
            var titleAttr = ExtractAttribute(attrs, "title");
            var classAttr = ExtractAttribute(attrs, "class") ?? string.Empty;

            if (!string.IsNullOrWhiteSpace(linkText) &&
                TryResolveWikiArticleTarget(href, titleAttr, classAttr, out var targetTitle, out var url))
            {
                mdSb.Append('[').Append(EscapeMarkdownLinkLabel(linkText)).Append("](").Append(url).Append(')');
                hasWikiLinks = true;
                if (seenLinks.Add(targetTitle))
                {
                    linkedTitles.Add(targetTitle);
                }
            }
            else
            {
                mdSb.Append(linkText);
            }

            pos = linkMatch.Index + linkMatch.Length;
        }

        // Expand math/script placeholders AFTER plain-text cleanup so regexes never touch LaTeX syntax
        var plain = ExpandInlinePlaceholders(CleanPlainText(plainSb.ToString()), mathEntries, scriptEntries, asLatex: false);
        var md = ExpandInlinePlaceholders(CleanPlainText(mdSb.ToString()), mathEntries, scriptEntries, asLatex: true);

        return new ExtractedText(plain, md, linkedTitles, hasWikiLinks);
    }

    public static string StripTags(string html)
    {
        if (string.IsNullOrEmpty(html))
        {
            return string.Empty;
        }

        var noTags = HtmlTagRegex().Replace(html, string.Empty);
        return WebUtility.HtmlDecode(noTags);
    }

    public static string CleanPlainText(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        var decoded = WebUtility.HtmlDecode(text)
            .Replace('\u00A0', ' ')
            .Replace("\u2060", string.Empty)
            .Replace("\u200B", string.Empty)
            .Replace("\uFEFF", string.Empty);

        decoded = MultiWhitespaceRegex().Replace(decoded, " ").Trim();
        decoded = PronunciationParenRegex().Replace(decoded, string.Empty);
        decoded = ResidualPronunciationParenRegex().Replace(decoded, string.Empty);
        decoded = MultiWhitespaceRegex().Replace(decoded, " ").Trim();
        decoded = SpaceBeforePunctuationRegex().Replace(decoded, "$1");
        return decoded;
    }

    private static string CleanInlineSpacing(string text)
    {
        var decoded = WebUtility.HtmlDecode(text)
            .Replace('\u00A0', ' ')
            .Replace("\u2060", string.Empty)
            .Replace("\u200B", string.Empty);
        return MultiWhitespaceRegex().Replace(decoded, " ").Trim();
    }

    private static string EscapeMarkdownLinkLabel(string label) =>
        label.Replace("[", "\\[").Replace("]", "\\]");

    private static bool TryResolveWikiArticleTarget(
        string? href,
        string? titleAttr,
        string classAttr,
        out string targetTitle,
        out string canonicalUrl)
    {
        targetTitle = string.Empty;
        canonicalUrl = string.Empty;

        if (string.IsNullOrWhiteSpace(href) || !href.StartsWith("/wiki/", StringComparison.Ordinal))
        {
            return false;
        }

        if (classAttr.Contains("new", StringComparison.OrdinalIgnoreCase) ||
            classAttr.Contains("image", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var rawPath = href["/wiki/".Length..];
        var hashIdx = rawPath.IndexOf('#');
        var pagePart = hashIdx >= 0 ? rawPath[..hashIdx] : rawPath;
        if (string.IsNullOrWhiteSpace(pagePart))
        {
            return false;
        }

        var decoded = Uri.UnescapeDataString(pagePart);
        if (IsNonArticleNamespace(decoded))
        {
            return false;
        }

        targetTitle = MathsTerm.NormalizeKey(decoded);
        if (string.IsNullOrWhiteSpace(targetTitle) && !string.IsNullOrWhiteSpace(titleAttr))
        {
            targetTitle = MathsTerm.NormalizeKey(titleAttr);
        }

        if (string.IsNullOrWhiteSpace(targetTitle))
        {
            return false;
        }

        canonicalUrl = MathsTerm.BuildWikipediaUrl(targetTitle);
        return true;
    }

    public static bool IsNonArticleNamespace(string title)
    {
        var colonIdx = title.IndexOf(':');
        if (colonIdx <= 0)
        {
            return false;
        }

        var ns = title[..colonIdx].Trim().Replace('_', ' ');
        return ns.Equals("File", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Image", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Category", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Help", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Wikipedia", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Special", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Template", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Template talk", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Portal", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Talk", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("User", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Module", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Draft", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("MediaWiki", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("Book", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("wikt", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("s", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("b", StringComparison.OrdinalIgnoreCase)
            || ns.Equals("commons", StringComparison.OrdinalIgnoreCase);
    }

    private static string RemoveNonContentElements(string html)
    {
        var result = html;
        result = StyleOrScriptRegex().Replace(result, string.Empty);
        result = FigureBlockRegex().Replace(result, string.Empty);
        result = RemoveElementsByClass(result, "div", ["shortdescription", "hatnote", "navbox", "sidebar", "infobox", "thumb", "toc", "reflist", "mbox-small", "ambox", "ombox", "portal", "noprint"]);
        return result;
    }

    private static string RemoveInlineNoise(string html)
    {
        var result = StyleOrScriptRegex().Replace(html, string.Empty);
        result = SelfClosingLinkRegex().Replace(result, string.Empty);
        result = RemoveElementsByClass(result, "sup", ["reference", "noprint", "Inline-Template"]);
        result = RemoveElementsByClass(result, "span", ["IPA", "noprint", "mw-editsection"]);
        result = MathAnnotationRegex().Replace(result, string.Empty);
        return result;
    }

    private static string ReplaceMathElementsWithPlaceholders(
        string html,
        List<MathMlRenderer.RenderedMath> mathEntries)
    {
        if (!html.Contains("<math", StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        var sb = new StringBuilder(html.Length);
        var pos = 0;
        while (pos < html.Length)
        {
            var m = MathOpenTagRegex().Match(html, pos);
            if (!m.Success)
            {
                sb.Append(html, pos, html.Length - pos);
                break;
            }

            sb.Append(html, pos, m.Index - pos);
            var closeIdx = FindMatchingClosingTag(html, "math", m.Index + m.Length);
            if (closeIdx < 0)
            {
                sb.Append(html, m.Index, html.Length - m.Index);
                break;
            }

            var endAfterClose = closeIdx + "</math>".Length;
            var mathHtml = html[m.Index..endAfterClose];
            if (MathMlRenderer.TryRender(mathHtml, out var rendered))
            {
                var idx = mathEntries.Count;
                mathEntries.Add(rendered);
                sb.Append('\uE000').Append('M').Append(idx).Append('\uE001');
            }
            else
            {
                sb.Append(StripTags(mathHtml));
            }

            pos = endAfterClose;
        }

        return sb.ToString();
    }

    private static string ReplaceHtmlScriptsWithPlaceholders(
        string html,
        List<ScriptPlaceholder> scriptEntries)
    {
        if (!html.Contains("<sup", StringComparison.OrdinalIgnoreCase) &&
            !html.Contains("<sub", StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        var sb = new StringBuilder(html.Length);
        var pos = 0;
        while (pos < html.Length)
        {
            var m = HtmlScriptOpenTagRegex().Match(html, pos);
            if (!m.Success)
            {
                sb.Append(html, pos, html.Length - pos);
                break;
            }

            sb.Append(html, pos, m.Index - pos);
            var tag = m.Groups[1].Value.ToLowerInvariant();
            var innerStart = m.Index + m.Length;
            var closeIdx = FindMatchingClosingTag(html, tag, innerStart);
            if (closeIdx < 0)
            {
                sb.Append(html, m.Index, html.Length - m.Index);
                break;
            }

            var innerHtml = html[innerStart..closeIdx];
            var innerText = CleanInlineSpacing(StripTags(innerHtml));
            if (!string.IsNullOrWhiteSpace(innerText))
            {
                var idx = scriptEntries.Count;
                scriptEntries.Add(new ScriptPlaceholder(tag == "sup", innerText, innerText));
                sb.Append('\uE000').Append('S').Append(idx).Append('\uE001');
            }

            pos = closeIdx + tag.Length + 3;
        }

        return sb.ToString();
    }

    private static string ExpandInlinePlaceholders(
        string text,
        List<MathMlRenderer.RenderedMath> mathEntries,
        List<ScriptPlaceholder> scriptEntries,
        bool asLatex)
    {
        if (mathEntries.Count == 0 && scriptEntries.Count == 0)
        {
            return text;
        }

        var sb = new StringBuilder(text.Length + mathEntries.Count * 16);
        var pos = 0;
        while (pos < text.Length)
        {
            var start = text.IndexOf('\uE000', pos);
            if (start < 0)
            {
                sb.Append(text, pos, text.Length - pos);
                break;
            }

            if (start > pos)
            {
                sb.Append(text, pos, start - pos);
            }

            var end = text.IndexOf('\uE001', start + 1);
            if (end < 0 || end - start < 3)
            {
                sb.Append(text, start, text.Length - start);
                break;
            }

            var kind = text[start + 1];
            var idxSpan = text.AsSpan(start + 2, end - start - 2);
            if (int.TryParse(idxSpan, out var idx))
            {
                if (kind == 'M' && idx >= 0 && idx < mathEntries.Count)
                {
                    var entry = mathEntries[idx];
                    var rendered = asLatex ? $"${entry.Latex}$" : entry.PlainText;

                    if (sb.Length > 0 && NeedsLeadingMathSpace(sb[^1]))
                    {
                        sb.Append(' ');
                    }

                    sb.Append(rendered);

                    var nextIdx = end + 1;
                    if (nextIdx < text.Length && NeedsTrailingMathSpace(text[nextIdx]))
                    {
                        sb.Append(' ');
                    }
                }
                else if (kind == 'S' && idx >= 0 && idx < scriptEntries.Count)
                {
                    var script = scriptEntries[idx];
                    if (asLatex)
                    {
                        var tag = script.IsSup ? "sup" : "sub";
                        sb.Append('<').Append(tag).Append('>').Append(script.MarkdownInner).Append("</").Append(tag).Append('>');
                    }
                    else
                    {
                        var marker = script.IsSup ? '^' : '_';
                        var inner = script.PlainInner.Length > 1 && script.PlainInner.Any(c => !char.IsLetterOrDigit(c))
                            ? $"({script.PlainInner})"
                            : script.PlainInner;
                        sb.Append(marker).Append(inner);
                    }
                }
            }

            pos = end + 1;
        }

        return sb.ToString();
    }

    private static bool NeedsLeadingMathSpace(char prev) =>
        char.IsLetterOrDigit(prev) || prev is ')' or ']' or '}' or ',' or ';' or ':';

    private static bool NeedsTrailingMathSpace(char next) =>
        char.IsLetterOrDigit(next) || next is '(' or '[';

    private static string RemoveElementsByClass(string html, string tagName, string[] excludedClasses)
    {
        if (!html.Contains("<" + tagName, StringComparison.OrdinalIgnoreCase))
        {
            return html;
        }

        var openRegex = tagName switch
        {
            "div" => DivOpenTagRegex(),
            "sup" => SupOpenTagRegex(),
            "span" => SpanOpenTagRegex(),
            _ => DivOpenTagRegex()
        };

        var sb = new StringBuilder(html.Length);
        var pos = 0;
        while (pos < html.Length)
        {
            var m = openRegex.Match(html, pos);
            if (!m.Success)
            {
                sb.Append(html, pos, html.Length - pos);
                break;
            }

            var attrs = m.Groups[1].Value;
            var classAttr = ExtractAttribute(attrs, "class") ?? string.Empty;
            var shouldDrop = false;
            foreach (var cls in excludedClasses)
            {
                if (classAttr.Contains(cls, StringComparison.OrdinalIgnoreCase))
                {
                    shouldDrop = true;
                    break;
                }
            }

            if (!shouldDrop)
            {
                sb.Append(html, pos, (m.Index + m.Length) - pos);
                pos = m.Index + m.Length;
                continue;
            }

            sb.Append(html, pos, m.Index - pos);
            var closeIdx = FindMatchingClosingTag(html, tagName, m.Index + m.Length);
            pos = closeIdx >= 0 ? closeIdx + tagName.Length + 3 : html.Length;
        }

        return sb.ToString();
    }

    private static bool IsNonContentTable(string attrs)
    {
        var classAttr = ExtractAttribute(attrs, "class") ?? string.Empty;
        return classAttr.Contains("infobox", StringComparison.OrdinalIgnoreCase)
            || classAttr.Contains("navbox", StringComparison.OrdinalIgnoreCase)
            || classAttr.Contains("sidebar", StringComparison.OrdinalIgnoreCase)
            || classAttr.Contains("ambox", StringComparison.OrdinalIgnoreCase)
            || classAttr.Contains("mbox", StringComparison.OrdinalIgnoreCase)
            || classAttr.Contains("metadata", StringComparison.OrdinalIgnoreCase);
    }

    private static List<ExtractedText> ExtractListItems(string listInnerHtml)
    {
        var items = new List<ExtractedText>();
        var pos = 0;
        while (pos < listInnerHtml.Length)
        {
            var m = LiOpenTagRegex().Match(listInnerHtml, pos);
            if (!m.Success)
            {
                break;
            }

            var innerStart = m.Index + m.Length;
            var closeIdx = FindMatchingClosingTag(listInnerHtml, "li", innerStart);
            if (closeIdx < 0)
            {
                break;
            }

            var itemHtml = listInnerHtml[innerStart..closeIdx];
            var extracted = ConvertFragment(itemHtml);
            if (!string.IsNullOrWhiteSpace(extracted.PlainText))
            {
                items.Add(extracted);
            }

            pos = closeIdx + "</li>".Length;
        }

        return items;
    }

    private static List<ExtractedText> ExtractDefinitionListItems(string dlInnerHtml)
    {
        var items = new List<ExtractedText>();
        var pos = 0;
        ExtractedText? pendingTerm = null;

        while (pos < dlInnerHtml.Length)
        {
            var m = DtOrDdOpenTagRegex().Match(dlInnerHtml, pos);
            if (!m.Success)
            {
                break;
            }

            var tag = m.Groups[1].Value.ToLowerInvariant();
            var innerStart = m.Index + m.Length;
            var closeIdx = FindMatchingClosingTag(dlInnerHtml, tag, innerStart);
            if (closeIdx < 0)
            {
                break;
            }

            var innerHtml = dlInnerHtml[innerStart..closeIdx];
            var extracted = ConvertFragment(innerHtml);
            pos = closeIdx + tag.Length + 3;

            if (tag == "dt")
            {
                if (pendingTerm is not null && !string.IsNullOrWhiteSpace(pendingTerm.PlainText))
                {
                    items.Add(pendingTerm);
                }

                pendingTerm = extracted;
            }
            else if (tag == "dd")
            {
                if (string.IsNullOrWhiteSpace(extracted.PlainText))
                {
                    continue;
                }

                if (pendingTerm is not null && !string.IsNullOrWhiteSpace(pendingTerm.PlainText))
                {
                    var combinedPlain = $"{pendingTerm.PlainText}: {extracted.PlainText}";
                    var combinedMd = $"{pendingTerm.MarkdownText}: {extracted.MarkdownText}";
                    var combinedLinks = pendingTerm.LinkedPageTitles
                        .Concat(extracted.LinkedPageTitles)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    items.Add(new ExtractedText(
                        combinedPlain,
                        combinedMd,
                        combinedLinks,
                        pendingTerm.HasWikiLinks || extracted.HasWikiLinks));
                    pendingTerm = null;
                }
                else
                {
                    items.Add(extracted);
                }
            }
        }

        if (pendingTerm is not null && !string.IsNullOrWhiteSpace(pendingTerm.PlainText))
        {
            items.Add(pendingTerm);
        }

        return items;
    }

    private static List<ExtractedText> ExtractTableRows(string tableInnerHtml)
    {
        var rows = new List<ExtractedText>();
        var pos = 0;
        while (pos < tableInnerHtml.Length)
        {
            var trMatch = TrOpenTagRegex().Match(tableInnerHtml, pos);
            if (!trMatch.Success)
            {
                break;
            }

            var trInnerStart = trMatch.Index + trMatch.Length;
            var trEnd = FindMatchingClosingTag(tableInnerHtml, "tr", trInnerStart);
            if (trEnd < 0)
            {
                break;
            }

            var trInner = tableInnerHtml[trInnerStart..trEnd];
            pos = trEnd + "</tr>".Length;

            // Skip pure header rows (only <th>, no <td>)
            if (!TdOpenTagRegex().IsMatch(trInner))
            {
                continue;
            }

            var cells = new List<ExtractedText>();
            var cellPos = 0;
            while (cellPos < trInner.Length)
            {
                var cellMatch = CellOpenTagRegex().Match(trInner, cellPos);
                if (!cellMatch.Success)
                {
                    break;
                }

                var cellTag = cellMatch.Groups[1].Value.ToLowerInvariant();
                var cellInnerStart = cellMatch.Index + cellMatch.Length;
                var cellEnd = FindMatchingClosingTag(trInner, cellTag, cellInnerStart);
                if (cellEnd < 0)
                {
                    break;
                }

                var cellExtracted = ConvertFragment(trInner[cellInnerStart..cellEnd]);
                if (!string.IsNullOrWhiteSpace(cellExtracted.PlainText))
                {
                    cells.Add(cellExtracted);
                }

                cellPos = cellEnd + cellTag.Length + 3;
            }

            if (cells.Count == 0)
            {
                continue;
            }

            var plainRow = cells.Count == 1
                ? cells[0].PlainText
                : $"{cells[0].PlainText}: {string.Join(" — ", cells.Skip(1).Select(c => c.PlainText))}";
            var mdRow = cells.Count == 1
                ? cells[0].MarkdownText
                : $"{cells[0].MarkdownText}: {string.Join(" — ", cells.Skip(1).Select(c => c.MarkdownText))}";
            var rowLinks = cells
                .SelectMany(c => c.LinkedPageTitles)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            rows.Add(new ExtractedText(
                plainRow,
                mdRow,
                rowLinks,
                cells.Any(c => c.HasWikiLinks)));
        }

        return rows;
    }

    private static int FindSectionHeadingStart(string html, string anchor)
    {
        if (string.IsNullOrEmpty(anchor))
        {
            return -1;
        }

        // MediaWiki renders either: <div class="mw-heading ..."><h2 id="Anchor">...</h2></div>
        // or older <h2 ...><span class="mw-headline" id="Anchor">...</span></h2>
        var encodedAnchor = anchor.Replace("_", "&#95;");
        var candidates = new[] { $"id=\"{anchor}\"", $"id=\"{encodedAnchor}\"", $"id=\"{WebUtility.HtmlEncode(anchor)}\"" };

        var idPos = -1;
        foreach (var needle in candidates)
        {
            idPos = html.IndexOf(needle, StringComparison.Ordinal);
            if (idPos >= 0)
            {
                break;
            }
        }

        if (idPos < 0)
        {
            return -1;
        }

        // Walk back to the enclosing <div class="mw-heading or <h2..h6
        var searchStart = Math.Max(0, idPos - 180);
        var window = html[searchStart..idPos];
        var mwHeadingIdx = window.LastIndexOf("<div class=\"mw-heading", StringComparison.OrdinalIgnoreCase);
        if (mwHeadingIdx >= 0)
        {
            return searchStart + mwHeadingIdx;
        }

        var hIdx = window.LastIndexOf("<h", StringComparison.OrdinalIgnoreCase);
        return hIdx >= 0 ? searchStart + hIdx : idPos;
    }

    private static int FindEndOfHeadingElement(string html, int headingStart)
    {
        if (html.AsSpan(headingStart).StartsWith("<div", StringComparison.OrdinalIgnoreCase))
        {
            var openEnd = html.IndexOf('>', headingStart);
            if (openEnd >= 0)
            {
                var closeDiv = FindMatchingClosingTag(html, "div", openEnd + 1);
                if (closeDiv >= 0)
                {
                    return closeDiv + "</div>".Length;
                }
            }
        }

        var closeH = ClosingHeadingTagRegex().Match(html, headingStart);
        return closeH.Success ? closeH.Index + closeH.Length : headingStart;
    }

    private static int FindMatchingClosingTag(string html, string tagName, int startAfterOpenTag)
    {
        var depth = 1;
        var pos = startAfterOpenTag;
        var openToken = "<" + tagName;
        var closeToken = "</" + tagName;

        while (pos < html.Length)
        {
            var nextLt = html.IndexOf('<', pos);
            if (nextLt < 0)
            {
                return -1;
            }

            if (nextLt + closeToken.Length < html.Length &&
                html.AsSpan(nextLt, closeToken.Length).Equals(closeToken, StringComparison.OrdinalIgnoreCase) &&
                IsTagBoundary(html[nextLt + closeToken.Length]))
            {
                depth--;
                if (depth == 0)
                {
                    return nextLt;
                }

                pos = nextLt + closeToken.Length;
                continue;
            }

            if (nextLt + openToken.Length < html.Length &&
                html.AsSpan(nextLt, openToken.Length).Equals(openToken, StringComparison.OrdinalIgnoreCase) &&
                IsTagBoundary(html[nextLt + openToken.Length]))
            {
                // Make sure it isn't self-closing
                var gt = html.IndexOf('>', nextLt + openToken.Length);
                if (gt < 0)
                {
                    return -1;
                }

                if (html[gt - 1] != '/')
                {
                    depth++;
                }

                pos = gt + 1;
                continue;
            }

            pos = nextLt + 1;
        }

        return -1;
    }

    private static bool IsTagBoundary(char ch) =>
        ch == '>' || ch == '/' || char.IsWhiteSpace(ch);

    private static string? ExtractAttribute(string attrs, string name)
    {
        var idx = attrs.IndexOf(name + "=", StringComparison.OrdinalIgnoreCase);
        if (idx < 0)
        {
            return null;
        }

        var valStart = idx + name.Length + 1;
        if (valStart >= attrs.Length)
        {
            return null;
        }

        var quote = attrs[valStart];
        if (quote is '"' or '\'')
        {
            var valEnd = attrs.IndexOf(quote, valStart + 1);
            return valEnd > valStart ? WebUtility.HtmlDecode(attrs[(valStart + 1)..valEnd]) : null;
        }

        var end = valStart;
        while (end < attrs.Length && !char.IsWhiteSpace(attrs[end]))
        {
            end++;
        }

        return WebUtility.HtmlDecode(attrs[valStart..end]);
    }

    [GeneratedRegex(@"<div\b[^>]*\bclass=""[^""]*\bshortdescription\b[^""]*""[^>]*>(.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex ShortDescriptionRegex();

    [GeneratedRegex(@"<div\b[^>]*\bclass=""[^""]*\bhatnote\b[^""]*""[^>]*>(.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex HatnoteDivRegex();

    [GeneratedRegex(@"<div\b[^>]*\bclass=""mw-heading\b|<h[2-6]\b", RegexOptions.IgnoreCase)]
    private static partial Regex AnySectionHeadingRegex();

    [GeneratedRegex(@"</h[1-6]>", RegexOptions.IgnoreCase)]
    private static partial Regex ClosingHeadingTagRegex();

    [GeneratedRegex(@"<(p|ul|ol|dl|table|blockquote|math)\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex TopLevelBlockStartRegex();

    [GeneratedRegex(@"<div\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex DivOpenTagRegex();

    [GeneratedRegex(@"<sup\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex SupOpenTagRegex();

    [GeneratedRegex(@"<span\b([^>]*)>", RegexOptions.IgnoreCase)]
    private static partial Regex SpanOpenTagRegex();

    [GeneratedRegex(@"<math\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MathOpenTagRegex();

    [GeneratedRegex(@"<(sup|sub)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlScriptOpenTagRegex();

    [GeneratedRegex(@"<li\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex LiOpenTagRegex();

    [GeneratedRegex(@"<(dt|dd)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex DtOrDdOpenTagRegex();

    [GeneratedRegex(@"<tr\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex TrOpenTagRegex();

    [GeneratedRegex(@"<td\b", RegexOptions.IgnoreCase)]
    private static partial Regex TdOpenTagRegex();

    [GeneratedRegex(@"<(th|td)\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex CellOpenTagRegex();

    [GeneratedRegex(@"<a\b([^>]*)>(.*?)</a>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex AnchorTagRegex();

    [GeneratedRegex(@"<(style|script)\b[^>]*>.*?</\1>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex StyleOrScriptRegex();

    [GeneratedRegex(@"<figure\b[^>]*>.*?</figure>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex FigureBlockRegex();

    [GeneratedRegex(@"<link\b[^>]*/?>", RegexOptions.IgnoreCase)]
    private static partial Regex SelfClosingLinkRegex();

    [GeneratedRegex(@"<annotation\b[^>]*>.*?</annotation>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex MathAnnotationRegex();

    [GeneratedRegex(@"\s*\((?:(?:UK|US|listen|pronunciation|English|Italian|French|German|Greek|Latin)?[:\s]*(?:\/[^/\)]{2,60}\/|\[[^\]\)]{2,60}\])[,\s;]*)+\)", RegexOptions.IgnoreCase)]
    private static partial Regex PronunciationParenRegex();

    [GeneratedRegex(@"\s*\(\s*(?:(?:UK|US|English|Italian|French|German|Greek|Latin|Ancient Greek|pronunciation|listen)\s*:?\s*|[,;\s]+)*\)", RegexOptions.IgnoreCase)]
    private static partial Regex ResidualPronunciationParenRegex();

    [GeneratedRegex(@"<[^>]+>", RegexOptions.Singleline)]
    private static partial Regex HtmlTagRegex();

    [GeneratedRegex(@"\s+")]
    private static partial Regex MultiWhitespaceRegex();

    [GeneratedRegex(@"\s+([,.;:?!\)])")]
    private static partial Regex SpaceBeforePunctuationRegex();
}
