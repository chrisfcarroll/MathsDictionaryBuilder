using System.Net;
using System.Text;
using System.Xml.Linq;

namespace WikiMaths.Roles;

/// <summary>
/// Renders W3C Presentation MathML (<c>&lt;math&gt;...&lt;/math&gt;</c>) into both
/// readable ASCII/Unicode plain text and LaTeX markup using AOT-safe <see cref="XElement"/>.
/// </summary>
public static class MathMlRenderer
{
    public readonly record struct RenderedMath(string PlainText, string Latex, bool IsBlock);

    private static readonly Dictionary<string, string> UnicodeToLatexSymbols = new(StringComparer.Ordinal)
    {
        // Blackboard bold number systems
        ["ℕ"] = @"\mathbb{N}",
        ["ℤ"] = @"\mathbb{Z}",
        ["ℚ"] = @"\mathbb{Q}",
        ["ℝ"] = @"\mathbb{R}",
        ["ℂ"] = @"\mathbb{C}",
        ["ℍ"] = @"\mathbb{H}",
        ["ℙ"] = @"\mathbb{P}",
        ["𝔽"] = @"\mathbb{F}",
        ["𝕂"] = @"\mathbb{K}",

        // Greek lowercase & uppercase
        ["α"] = @"\alpha", ["β"] = @"\beta", ["γ"] = @"\gamma", ["δ"] = @"\delta",
        ["ε"] = @"\varepsilon", ["ϵ"] = @"\epsilon", ["ζ"] = @"\zeta", ["η"] = @"\eta",
        ["θ"] = @"\theta", ["ϑ"] = @"\vartheta", ["ι"] = @"\iota", ["κ"] = @"\kappa",
        ["λ"] = @"\lambda", ["μ"] = @"\mu", ["ν"] = @"\nu", ["ξ"] = @"\xi",
        ["π"] = @"\pi", ["ϖ"] = @"\varpi", ["ρ"] = @"\rho", ["ϱ"] = @"\varrho",
        ["σ"] = @"\sigma", ["ς"] = @"\varsigma", ["τ"] = @"\tau", ["υ"] = @"\upsilon",
        ["φ"] = @"\varphi", ["ϕ"] = @"\phi", ["χ"] = @"\chi", ["ψ"] = @"\psi", ["ω"] = @"\omega",
        ["Γ"] = @"\Gamma", ["Δ"] = @"\Delta", ["Θ"] = @"\Theta", ["Λ"] = @"\Lambda",
        ["Ξ"] = @"\Xi", ["Π"] = @"\Pi", ["Σ"] = @"\Sigma", ["Υ"] = @"\Upsilon",
        ["Φ"] = @"\Phi", ["Ψ"] = @"\Psi", ["Ω"] = @"\Omega",

        // Common maths symbols & operators
        ["∞"] = @"\infty", ["∅"] = @"\emptyset", ["∂"] = @"\partial", ["∇"] = @"\nabla",
        ["ℵ"] = @"\aleph", ["ℓ"] = @"\ell", ["ℏ"] = @"\hbar", ["℘"] = @"\wp",
        ["×"] = @"\times", ["⋅"] = @"\cdot", ["·"] = @"\cdot", ["∗"] = @"\ast", ["÷"] = @"\div",
        ["±"] = @"\pm", ["∓"] = @"\mp", ["∘"] = @"\circ", ["⊕"] = @"\oplus", ["⊗"] = @"\otimes",
        ["⊖"] = @"\ominus", ["⊙"] = @"\odot", ["−"] = "-", ["–"] = "-",
        ["≠"] = @"\neq", ["≤"] = @"\le", ["≥"] = @"\ge", ["≪"] = @"\ll", ["≫"] = @"\gg",
        ["≈"] = @"\approx", ["≡"] = @"\equiv", ["≢"] = @"\not\equiv", ["≅"] = @"\cong",
        ["∼"] = @"\sim", ["≃"] = @"\simeq", ["∝"] = @"\propto", ["≜"] = @"\triangleq",
        ["∈"] = @"\in", ["∉"] = @"\notin", ["∋"] = @"\ni", ["⊂"] = @"\subset", ["⊃"] = @"\supset",
        ["⊆"] = @"\subseteq", ["⊇"] = @"\supseteq", ["⊄"] = @"\not\subset", ["⊊"] = @"\subsetneq",
        ["∪"] = @"\cup", ["∩"] = @"\cap", ["∖"] = @"\setminus", ["⊔"] = @"\sqcup", ["⊓"] = @"\sqcap",
        ["→"] = @"\to", ["←"] = @"\leftarrow", ["↔"] = @"\leftrightarrow", ["↦"] = @"\mapsto",
        ["⇒"] = @"\Rightarrow", ["⇐"] = @"\Leftarrow", ["⇔"] = @"\Leftrightarrow",
        ["⟶"] = @"\longrightarrow", ["⟹"] = @"\Longrightarrow", ["⟺"] = @"\Longleftrightarrow",
        ["∀"] = @"\forall", ["∃"] = @"\exists", ["∄"] = @"\nexists", ["¬"] = @"\neg",
        ["∧"] = @"\land", ["∨"] = @"\lor", ["⊢"] = @"\vdash", ["⊨"] = @"\models",
        ["∑"] = @"\sum", ["∏"] = @"\prod", ["∐"] = @"\coprod", ["∫"] = @"\int", ["∮"] = @"\oint",
        ["⋃"] = @"\bigcup", ["⋂"] = @"\bigcap", ["⨁"] = @"\bigoplus", ["⨂"] = @"\bigotimes",
        ["⊥"] = @"\perp", ["∥"] = @"\parallel", ["∠"] = @"\angle", ["△"] = @"\triangle",
        ["…"] = @"\ldots", ["⋯"] = @"\cdots", ["⋮"] = @"\vdots", ["⋱"] = @"\ddots",
        ["′"] = "'", ["″"] = "''", ["⟨"] = @"\langle", ["⟩"] = @"\rangle",
        ["⌊"] = @"\lfloor", ["⌋"] = @"\rfloor", ["⌈"] = @"\lceil", ["⌉"] = @"\rceil",
        ["∣"] = @"\mid", ["∤"] = @"\nmid", ["‖"] = @"\|", ["†"] = @"\dagger",
        ["{"] = @"\{", ["}"] = @"\}", ["%"] = @"\%", ["&"] = @"\&", ["#"] = @"\#"
    };

    private static readonly HashSet<string> StandardLatexOperators = new(StringComparer.Ordinal)
    {
        "sin", "cos", "tan", "cot", "sec", "csc", "arcsin", "arccos", "arctan",
        "sinh", "cosh", "tanh", "coth", "exp", "log", "ln", "lg", "lim", "limsup", "liminf",
        "max", "min", "sup", "inf", "arg", "deg", "det", "dim", "gcd", "hom", "ker", "Pr", "mod"
    };

    private static readonly HashSet<string> BinaryOrRelationOps = new(StringComparer.Ordinal)
    {
        "=", "≠", "<", ">", "≤", "≥", "≪", "≫", "≈", "≡", "≢", "≅", "∼", "≃", "∝",
        "+", "−", "-", "±", "∓", "×", "⋅", "·", "∗", "÷", "∘", "⊕", "⊗",
        "∈", "∉", "∋", "⊂", "⊃", "⊆", "⊇", "⊄", "∪", "∩", "∖",
        "→", "←", "↔", "↦", "⇒", "⇐", "⇔", "⟶", "⟹", "⟺",
        "∧", "∨", "⊢", "⊨", "∣", "∤", "⊥", "∥"
    };

    private static readonly HashSet<string> BigOperators = new(StringComparer.Ordinal)
    {
        @"\sum", @"\prod", @"\coprod", @"\int", @"\oint", @"\lim", @"\limsup", @"\liminf",
        @"\sup", @"\inf", @"\max", @"\min", @"\bigcup", @"\bigcap", @"\bigoplus", @"\bigotimes"
    };

    public static bool TryRender(string mathHtml, out RenderedMath rendered)
    {
        rendered = default;
        if (string.IsNullOrWhiteSpace(mathHtml))
        {
            return false;
        }

        try
        {
            var root = XElement.Parse(mathHtml, LoadOptions.PreserveWhitespace);
            var displayAttr = root.Attribute("display")?.Value;
            var classAttr = root.Attribute("class")?.Value ?? string.Empty;
            var isBlock = string.Equals(displayAttr, "block", StringComparison.OrdinalIgnoreCase) ||
                          classAttr.Contains("mwe-math-element-block", StringComparison.OrdinalIgnoreCase);

            var plain = NormalizeMathPlainText(RenderPlain(root));
            var latex = NormalizeLatex(RenderLatex(root));
            if (string.IsNullOrWhiteSpace(plain) && string.IsNullOrWhiteSpace(latex))
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(latex))
            {
                latex = plain;
            }

            if (string.IsNullOrWhiteSpace(plain))
            {
                plain = latex;
            }

            rendered = new RenderedMath(plain, latex, isBlock);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string RenderPlain(XElement el)
    {
        var name = el.Name.LocalName;
        var children = el.Elements().ToList();

        switch (name)
        {
            case "annotation":
            case "annotation-xml":
            case "mphantom":
                return string.Empty;

            case "mspace":
                return " ";

            case "mtext":
                return CleanTextPreserveBoundarySpace(el.Value);

            case "mi":
            case "mn":
                return CleanAtomText(el.Value);

            case "mo":
            {
                var op = CleanAtomText(el.Value);
                if (string.IsNullOrEmpty(op))
                {
                    return string.Empty;
                }

                if (BinaryOrRelationOps.Contains(op))
                {
                    return $" {op} ";
                }

                if (op is "," or ";" or ":")
                {
                    return op + " ";
                }

                return op;
            }

            case "mfrac":
            {
                if (children.Count < 2)
                {
                    return RenderPlainChildren(children);
                }

                var num = NormalizeMathPlainText(RenderPlain(children[0]));
                var den = NormalizeMathPlainText(RenderPlain(children[1]));
                return $"{WrapPlainIfCompound(num)}/{WrapPlainIfCompound(den)}";
            }

            case "msup":
            {
                if (children.Count < 2)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var exp = NormalizeMathPlainText(RenderPlain(children[1]));
                if (exp is "'" or "′" or "''" or "″")
                {
                    return $"{baseText}{exp}";
                }

                return $"{WrapPlainBaseIfCompound(baseText)}^{WrapPlainScript(exp)}";
            }

            case "msub":
            {
                if (children.Count < 2)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var sub = NormalizeMathPlainText(RenderPlain(children[1]));
                return $"{WrapPlainBaseIfCompound(baseText)}_{WrapPlainScript(sub)}";
            }

            case "msubsup":
            {
                if (children.Count < 3)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var sub = NormalizeMathPlainText(RenderPlain(children[1]));
                var sup = NormalizeMathPlainText(RenderPlain(children[2]));
                return $"{WrapPlainBaseIfCompound(baseText)}_{WrapPlainScript(sub)}^{WrapPlainScript(sup)}";
            }

            case "msqrt":
            {
                var inner = NormalizeMathPlainText(RenderPlainChildren(children));
                return IsSimpleAtom(inner) ? $"√{inner}" : $"√({inner})";
            }

            case "mroot":
            {
                if (children.Count < 2)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var idx = NormalizeMathPlainText(RenderPlain(children[1]));
                return idx switch
                {
                    "3" => IsSimpleAtom(baseText) ? $"∛{baseText}" : $"∛({baseText})",
                    "4" => IsSimpleAtom(baseText) ? $"∜{baseText}" : $"∜({baseText})",
                    _ => $"root({idx}, {baseText})"
                };
            }

            case "mover":
            {
                if (children.Count < 2)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var over = NormalizeMathPlainText(RenderPlain(children[1]));
                return over switch
                {
                    "→" => $"vec({baseText})",
                    "¯" or "‾" or "—" or "-" => $"bar({baseText})",
                    "^" or "ˆ" => $"hat({baseText})",
                    "~" or "˜" => $"tilde({baseText})",
                    _ => baseText
                };
            }

            case "munder":
            {
                if (children.Count < 2)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var under = NormalizeMathPlainText(RenderPlain(children[1]));
                return $"{baseText}_{WrapPlainScript(under)}";
            }

            case "munderover":
            {
                if (children.Count < 3)
                {
                    return RenderPlainChildren(children);
                }

                var baseText = NormalizeMathPlainText(RenderPlain(children[0]));
                var under = NormalizeMathPlainText(RenderPlain(children[1]));
                var over = NormalizeMathPlainText(RenderPlain(children[2]));
                return $"{baseText}_{WrapPlainScript(under)}^{WrapPlainScript(over)}";
            }

            case "mtable":
            {
                var rows = children
                    .Where(c => c.Name.LocalName == "mtr")
                    .Select(RenderPlain)
                    .Where(r => !string.IsNullOrWhiteSpace(r));
                return string.Join("; ", rows);
            }

            case "mtr":
            {
                var cells = children
                    .Where(c => c.Name.LocalName == "mtd")
                    .Select(c => NormalizeMathPlainText(RenderPlain(c)))
                    .Where(c => !string.IsNullOrWhiteSpace(c));
                return string.Join(" ", cells);
            }

            case "mtd":
            case "math":
            case "mrow":
            case "mstyle":
            case "mpadded":
            case "semantics":
            default:
                return children.Count > 0 ? RenderPlainChildren(children) : CleanAtomText(el.Value);
        }
    }

    private static string RenderPlainChildren(List<XElement> children)
    {
        var sb = new StringBuilder();
        for (var i = 0; i < children.Count; i++)
        {
            var part = RenderPlain(children[i]);
            if (string.IsNullOrEmpty(part))
            {
                continue;
            }

            // Insert space between adjacent words/text atoms when neither side already separates them
            if (sb.Length > 0 && NeedsWordSeparator(sb[^1], part[0], children[i - 1], children[i]))
            {
                sb.Append(' ');
            }

            sb.Append(part);
        }

        return sb.ToString();
    }

    private static bool NeedsWordSeparator(char prevChar, char nextChar, XElement prevEl, XElement nextEl)
    {
        if (char.IsWhiteSpace(prevChar) || char.IsWhiteSpace(nextChar))
        {
            return false;
        }

        if (prevEl.Name.LocalName == "mtext" || nextEl.Name.LocalName == "mtext")
        {
            return char.IsLetterOrDigit(prevChar) && char.IsLetterOrDigit(nextChar);
        }

        // Standard multi-letter math operator like "sin x" or "mod n"
        if (prevEl.Name.LocalName == "mi" && prevEl.Value.Trim().Length > 1 && char.IsLetterOrDigit(nextChar))
        {
            return true;
        }

        return false;
    }

    private static string RenderLatex(XElement el)
    {
        var name = el.Name.LocalName;
        var children = el.Elements().ToList();

        switch (name)
        {
            case "annotation":
            case "annotation-xml":
            case "mphantom":
                return string.Empty;

            case "mspace":
                return @"\,";

            case "mtext":
            {
                var text = CleanTextPreserveBoundarySpace(el.Value);
                if (string.IsNullOrWhiteSpace(text))
                {
                    return @"\ ";
                }

                return $@"\text{{{EscapeLatexText(text)}}}";
            }

            case "mn":
                return CleanAtomText(el.Value);

            case "mi":
            {
                var raw = CleanAtomText(el.Value);
                if (string.IsNullOrEmpty(raw))
                {
                    return string.Empty;
                }

                if (UnicodeToLatexSymbols.TryGetValue(raw, out var mapped))
                {
                    return mapped;
                }

                if (StandardLatexOperators.Contains(raw))
                {
                    return "\\" + raw;
                }

                if (raw.Length > 1 && raw.All(char.IsAsciiLetter))
                {
                    return $@"\operatorname{{{raw}}}";
                }

                return MapUnicodeStringToLatex(raw);
            }

            case "mo":
            {
                var raw = CleanAtomText(el.Value);
                if (string.IsNullOrEmpty(raw))
                {
                    return string.Empty;
                }

                if (UnicodeToLatexSymbols.TryGetValue(raw, out var mapped))
                {
                    return mapped;
                }

                return MapUnicodeStringToLatex(raw);
            }

            case "mfrac":
            {
                if (children.Count < 2)
                {
                    return RenderLatexChildren(children);
                }

                var num = NormalizeLatex(RenderLatex(children[0]));
                var den = NormalizeLatex(RenderLatex(children[1]));
                return $@"\frac{{{num}}}{{{den}}}";
            }

            case "msup":
            {
                if (children.Count < 2)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var exp = NormalizeLatex(RenderLatex(children[1]));
                if (exp is "'" or "''")
                {
                    return $"{baseTex}{exp}";
                }

                return $"{WrapLatexBaseIfNeeded(baseTex)}^{FormatLatexScript(exp)}";
            }

            case "msub":
            {
                if (children.Count < 2)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var sub = NormalizeLatex(RenderLatex(children[1]));
                return $"{WrapLatexBaseIfNeeded(baseTex)}_{FormatLatexScript(sub)}";
            }

            case "msubsup":
            {
                if (children.Count < 3)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var sub = NormalizeLatex(RenderLatex(children[1]));
                var sup = NormalizeLatex(RenderLatex(children[2]));
                return $"{WrapLatexBaseIfNeeded(baseTex)}_{FormatLatexScript(sub)}^{FormatLatexScript(sup)}";
            }

            case "msqrt":
            {
                var inner = NormalizeLatex(RenderLatexChildren(children));
                return $@"\sqrt{{{inner}}}";
            }

            case "mroot":
            {
                if (children.Count < 2)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var idx = NormalizeLatex(RenderLatex(children[1]));
                return $@"\sqrt[{idx}]{{{baseTex}}}";
            }

            case "mover":
            {
                if (children.Count < 2)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var overRaw = CleanAtomText(children[1].Value);
                return overRaw switch
                {
                    "→" => baseTex.Length == 1 ? $@"\vec{{{baseTex}}}" : $@"\overrightarrow{{{baseTex}}}",
                    "¯" or "‾" or "—" or "-" => $@"\overline{{{baseTex}}}",
                    "^" or "ˆ" => $@"\hat{{{baseTex}}}",
                    "~" or "˜" => $@"\tilde{{{baseTex}}}",
                    "˙" => $@"\dot{{{baseTex}}}",
                    _ => $@"\overset{{{NormalizeLatex(RenderLatex(children[1]))}}}{{{baseTex}}}"
                };
            }

            case "munder":
            {
                if (children.Count < 2)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var underTex = NormalizeLatex(RenderLatex(children[1]));
                return BigOperators.Contains(baseTex)
                    ? $"{baseTex}_{{{underTex}}}"
                    : $@"\underset{{{underTex}}}{{{baseTex}}}";
            }

            case "munderover":
            {
                if (children.Count < 3)
                {
                    return RenderLatexChildren(children);
                }

                var baseTex = NormalizeLatex(RenderLatex(children[0]));
                var underTex = NormalizeLatex(RenderLatex(children[1]));
                var overTex = NormalizeLatex(RenderLatex(children[2]));
                return $"{baseTex}_{{{underTex}}}^{{{overTex}}}";
            }

            case "mtable":
            {
                var rows = children
                    .Where(c => c.Name.LocalName == "mtr")
                    .Select(RenderLatex)
                    .Where(r => !string.IsNullOrWhiteSpace(r))
                    .ToList();
                if (rows.Count == 0)
                {
                    return string.Empty;
                }

                return $@"\begin{{aligned}} {string.Join(@" \\ ", rows)} \end{{aligned}}";
            }

            case "mtr":
            {
                var cells = children
                    .Where(c => c.Name.LocalName == "mtd")
                    .Select(c => NormalizeLatex(RenderLatex(c)));
                return string.Join(" & ", cells);
            }

            case "mtd":
            case "math":
            case "mrow":
            case "mstyle":
            case "mpadded":
            case "semantics":
            default:
                return children.Count > 0 ? RenderLatexChildren(children) : MapUnicodeStringToLatex(CleanAtomText(el.Value));
        }
    }

    private static string RenderLatexChildren(List<XElement> children)
    {
        var sb = new StringBuilder();
        foreach (var child in children)
        {
            var part = RenderLatex(child);
            if (string.IsNullOrEmpty(part))
            {
                continue;
            }

            // Avoid concatenating a backslash command directly into a following ASCII letter (e.g., \to x)
            if (sb.Length > 0 && NeedsLatexTokenSpace(sb, part))
            {
                sb.Append(' ');
            }

            sb.Append(part);
        }

        return sb.ToString();
    }

    private static bool NeedsLatexTokenSpace(StringBuilder current, string next)
    {
        var prev = current[^1];
        var first = next[0];

        if (char.IsWhiteSpace(prev) || char.IsWhiteSpace(first))
        {
            return false;
        }

        // Prevent "\alpha" + "x" -> "\alphax"
        if (char.IsAsciiLetter(first) && EndsWithLatexCommand(current))
        {
            return true;
        }

        // Space after commas and around binary/relational commands for readability
        if (prev == ',')
        {
            return true;
        }

        if (prev is '=' or '<' or '>' or '+' or '-' && first is not ('=' or '<' or '>' or '+' or '-' or ')' or ']' or ',' or ';'))
        {
            return true;
        }

        if (first is '=' or '<' or '>' or '+' or '-' && prev is not ('(' or '[' or '{' or '=' or '<' or '>' or '+' or '-'))
        {
            return true;
        }

        return false;
    }

    private static bool EndsWithLatexCommand(StringBuilder sb)
    {
        var i = sb.Length - 1;
        if (i < 1 || !char.IsAsciiLetter(sb[i]))
        {
            return false;
        }

        while (i >= 0 && char.IsAsciiLetter(sb[i]))
        {
            i--;
        }

        return i >= 0 && sb[i] == '\\';
    }

    private static string MapUnicodeStringToLatex(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(input.Length + 8);
        foreach (var rune in input.EnumerateRunes())
        {
            var s = rune.ToString();
            if (UnicodeToLatexSymbols.TryGetValue(s, out var mapped))
            {
                if (sb.Length > 0 && mapped.StartsWith('\\') && char.IsAsciiLetter(sb[^1]))
                {
                    sb.Append(' ');
                }

                sb.Append(mapped);
            }
            else
            {
                if (sb.Length > 0 && char.IsAsciiLetter(s[0]) && EndsWithLatexCommand(sb))
                {
                    sb.Append(' ');
                }

                sb.Append(s);
            }
        }

        return sb.ToString();
    }

    private static string EscapeLatexText(string text) =>
        text.Replace(@"\", @"\textbackslash{}")
            .Replace("{", @"\{")
            .Replace("}", @"\}")
            .Replace("%", @"\%")
            .Replace("&", @"\&")
            .Replace("#", @"\#")
            .Replace("$", @"\$")
            .Replace("_", @"\_")
            .Replace("^", @"\^{}");

    private static string FormatLatexScript(string script) =>
        script.Length == 1 && char.IsLetterOrDigit(script[0]) ? script : $"{{{script}}}";

    private static string WrapLatexBaseIfNeeded(string baseTex) =>
        baseTex.Contains('^') || baseTex.Contains('_') ? $"{{{baseTex}}}" : baseTex;

    private static string WrapPlainIfCompound(string s) =>
        IsSimpleAtom(s) ? s : $"({s})";

    private static string WrapPlainBaseIfCompound(string s) =>
        s.Contains(' ') && !(s.StartsWith('(') && s.EndsWith(')')) ? $"({s})" : s;

    private static string WrapPlainScript(string s) =>
        IsSimpleAtom(s) ? s : $"({s})";

    private static bool IsSimpleAtom(string s)
    {
        if (string.IsNullOrEmpty(s))
        {
            return true;
        }

        if (s.StartsWith('(') && s.EndsWith(')'))
        {
            return true;
        }

        if (s.Length <= 1)
        {
            return true;
        }

        return s.All(c => char.IsLetterOrDigit(c));
    }

    private static string CleanAtomText(string value) =>
        CleanTextPreserveBoundarySpace(value).Trim();

    private static string CleanTextPreserveBoundarySpace(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        var decoded = WebUtility.HtmlDecode(value)
            .Replace('\u00A0', ' ')
            .Replace("\u2061", string.Empty) // Function application invisible char
            .Replace("\u2062", string.Empty) // Invisible times
            .Replace("\u2063", string.Empty) // Invisible separator
            .Replace("\u200B", string.Empty)
            .Replace("\u2060", string.Empty);

        var hasLeading = decoded.Length > 0 && char.IsWhiteSpace(decoded[0]);
        var hasTrailing = decoded.Length > 0 && char.IsWhiteSpace(decoded[^1]);
        var trimmed = decoded.Trim();
        if (trimmed.Length == 0)
        {
            return hasLeading || hasTrailing ? " " : string.Empty;
        }

        return (hasLeading ? " " : string.Empty) + trimmed + (hasTrailing ? " " : string.Empty);
    }

    private static string NormalizeMathPlainText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(text.Length);
        var prevSpace = false;
        foreach (var ch in text.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                sb.Append(ch);
                prevSpace = false;
            }
        }

        return sb.ToString()
            .Replace("( ", "(")
            .Replace(" )", ")")
            .Replace("[ ", "[")
            .Replace(" ]", "]")
            .Replace(" ,", ",")
            .Replace(" ;", ";")
            .Replace(" :", ":")
            .Trim();
    }

    private static string NormalizeLatex(string tex)
    {
        if (string.IsNullOrWhiteSpace(tex))
        {
            return string.Empty;
        }

        var sb = new StringBuilder(tex.Length);
        var prevSpace = false;
        foreach (var ch in tex.Trim())
        {
            if (char.IsWhiteSpace(ch))
            {
                if (!prevSpace)
                {
                    sb.Append(' ');
                    prevSpace = true;
                }
            }
            else
            {
                sb.Append(ch);
                prevSpace = false;
            }
        }

        return sb.ToString().Trim();
    }
}
