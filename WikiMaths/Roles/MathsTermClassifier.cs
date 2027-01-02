using System.Text.RegularExpressions;
using WikiMaths.Models;

namespace WikiMaths.Roles;

public sealed partial class MathsTermClassifier
{
    private static readonly string[] MathsCategoryKeywords =
    [
        "mathematics", "mathematical", "algebra", "geometry", "geometric", "calculus",
        "analysis", "number theory", "number_theory", "numbers", "integer", "integers", "prime", "group theory",
        "group_theory", "ring theory", "ring_theory", "field theory", "field_theory",
        "topology", "topological", "metric", "vector", "matrix", "matrices", "logic",
        "set theory", "set_theory", "combinatorics", "graph theory", "graph_theory",
        "probability", "statistics", "arithmetic", "trigonometry", "functions", "equations",
        "theorems", "axioms", "manifolds", "category theory", "category_theory",
        "numerical", "optimization", "operators", "linear", "measure theory", "measure_theory",
        "order theory", "order_theory", "lattice", "polynomial", "differential", "integral",
        "fourier", "homology", "cohomology", "tensor", "sheaf", "morphism", "functor",
        "computability", "computational", "formal sciences", "formal_sciences",
        "binary operations", "binary_operations", "algebraic structures", "algebraic_structures",
        "integer sequences", "integer_sequences", "stochastic", "ergodic", "game theory",
        "game_theory", "information theory", "information_theory", "coding theory", "coding_theory",
        "polytopes", "polygons", "polyhedra", "conic", "symmetry", "fractals", "chaos",
        "dynamical systems", "dynamical_systems", "knots", "braids", "homotopy", "cohomolog",
        "representation theory", "representation_theory", "lie groups", "lie_groups", "galois",
        "binary relations", "equivalence relations", "conjectures", "inequalities",
        "formal theories", "axiomatic", "interpolation", "cryptography"
    ];

    private static readonly string[] MathsTitleDisambiguators =
    [
        "(mathematics)", "(algebra)", "(geometry)", "(topology)", "(logic)",
        "(set theory)", "(number theory)", "(group theory)", "(linear algebra)",
        "(probability)", "(statistics)", "(order theory)", "(category theory)",
        "(ring theory)", "(graph theory)", "(calculus)", "(analysis)", "(arithmetic)"
    ];

    private static readonly HashSet<string> ExcludedNonMathsTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Renaissance", "Ancient Greece", "Ancient Egypt", "Babylonia", "Mesopotamia",
        "Latin", "Ancient Greek", "Greek language", "English language", "French language",
        "German language", "Arabic", "Sanskrit", "Europe", "Asia", "Africa", "China",
        "India", "France", "Germany", "Italy", "England", "United States", "United Kingdom",
        "Pseudoscience", "Astrology", "Numerology", "Physics", "Chemistry", "Biology",
        "Economics", "Engineering", "Philosophy", "Computer science", "History",
        "ISBN", "ISSN", "DOI", "OCLC", "JSTOR", "ArXiv", "CiteSeerX", "S2CID",
        "Wayback Machine", "Wikipedia", "Encyclopædia Britannica", "Oxford English Dictionary",
        "Natural science", "Social science", "Humanities", "Science", "Technology",
        "18th century", "19th century", "20th century", "21st century", "Middle Ages",
        "Serial number", "Program analysis"
    };

    /// <summary>
    /// Pre-fetch title filter rejecting non-article namespaces, dates/centuries, meta lists, and non-maths disambiguators.
    /// </summary>
    public bool IsCandidateTermTitle(string rawTitle)
    {
        if (string.IsNullOrWhiteSpace(rawTitle))
        {
            return false;
        }

        var title = MathsTerm.NormalizeKey(rawTitle);
        if (title.Length < 2 || WikipediaHtmlParser.IsNonArticleNamespace(title))
        {
            return false;
        }

        if (ExcludedNonMathsTitles.Contains(title))
        {
            return false;
        }

        if (title.StartsWith("List of ", StringComparison.OrdinalIgnoreCase) ||
            title.StartsWith("History of ", StringComparison.OrdinalIgnoreCase) ||
            title.StartsWith("Outline of ", StringComparison.OrdinalIgnoreCase) ||
            title.StartsWith("Glossary of ", StringComparison.OrdinalIgnoreCase) ||
            title.StartsWith("Timeline of ", StringComparison.OrdinalIgnoreCase) ||
            title.StartsWith("Index of ", StringComparison.OrdinalIgnoreCase) ||
            title.StartsWith("Category:", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (YearOrCenturyRegex().IsMatch(title))
        {
            return false;
        }

        if (NonMathsDisambiguatorRegex().IsMatch(title))
        {
            return false;
        }

        return true;
    }

    public bool HasMathsSignal(
        string normalizedTitle,
        string shortDesc,
        string opening,
        IReadOnlyList<string> normalizedCategories)
    {
        if (ExcludedNonMathsTitles.Contains(normalizedTitle))
        {
            return false;
        }

        foreach (var disambig in MathsTitleDisambiguators)
        {
            if (normalizedTitle.Contains(disambig, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        foreach (var c in normalizedCategories)
        {
            if (c.Contains("serial numbers", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("identification numbers", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("telephone numbers", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var kw in MathsCategoryKeywords)
            {
                if (c.Contains(kw, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
        }

        return MathsLeadOpeningRegex().IsMatch(opening) ||
               MathsShortDescRegex().IsMatch(shortDesc);
    }

    public bool IsMathematicalPage(WikipediaPageContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var normalizedTitle = MathsTerm.NormalizeKey(page.Title);
        if (ExcludedNonMathsTitles.Contains(normalizedTitle))
        {
            return false;
        }

        var normalizedCategories = page.Categories.Select(c => c.Replace('_', ' ')).ToList();

        foreach (var c in normalizedCategories)
        {
            if (c.Contains("births", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("deaths", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Living people", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("mathematicians", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
        }

        var shortDesc = WikipediaHtmlParser.ExtractShortDescription(page.HtmlContent) ?? string.Empty;
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadText = WikipediaHtmlParser.ConvertFragment(leadHtml).PlainText;
        var opening = leadText.Length > 400 ? leadText[..400] : leadText;

        return HasMathsSignal(normalizedTitle, shortDesc, opening, normalizedCategories);
    }

    [GeneratedRegex(@"^(\d{1,4}\s*(BC|BCE|AD|CE)?|\d{4}s|\d{1,2}(st|nd|rd|th)\s+century(\s+BC)?)$", RegexOptions.IgnoreCase)]
    private static partial Regex YearOrCenturyRegex();

    [GeneratedRegex(@"\((film|song|album|band|novel|book|video game|TV series|television|comics|city|town|village|country|river|company|organization|sport|animal|plant|person|surname|given name|language|mythology|religion|history|biology|chemistry|medicine|anatomy|law|music|disambiguation)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex NonMathsDisambiguatorRegex();

    [GeneratedRegex(@"\bIn\s+(mathematics|algebra|abstract algebra|linear algebra|geometry|euclidean geometry|differential geometry|algebraic geometry|topology|general topology|algebraic topology|number theory|calculus|mathematical analysis|real analysis|complex analysis|functional analysis|set theory|mathematical logic|logic|combinatorics|graph theory|probability theory|probability|statistics|order theory|category theory|group theory|ring theory|field theory|arithmetic|trigonometry|measure theory|numerical analysis)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MathsLeadOpeningRegex();

    [GeneratedRegex(@"\b(mathematical|mathematics|algebraic|geometric|topological|arithmetic|number theory|theorem|conjecture|binary relation|binary operation|natural number|real number|complex number|rational number|number in \{)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MathsShortDescRegex();
}
