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
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow,
            WikidataQid: page.WikidataQid);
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
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow,
            WikidataQid: page.WikidataQid);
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
            ScrapedAtUtc: scrapedAtUtc ?? DateTimeOffset.UtcNow,
            WikidataQid: page.WikidataQid);
    }

    public static bool IsLikelyMathematicalDomainLink(string normalizedTitle)
    {
        if (NonDomainPersonLinks.Contains(normalizedTitle))
        {
            return false;
        }

        if (NonDomainInstitutionOrTitleRegex().IsMatch(normalizedTitle))
        {
            return false;
        }

        if (IsLikelyBiographicalOrNonMathsProperName(normalizedTitle))
        {
            return false;
        }

        return true;
    }

    private static bool IsLikelyBiographicalOrNonMathsProperName(string title)
    {
        // Possessives (e.g. "Fermat's Last Theorem", "Euclid's Elements") are mathematical results or works
        if (title.Contains("'s ", StringComparison.Ordinal) ||
            title.Contains("’s ", StringComparison.Ordinal) ||
            title.EndsWith("'s", StringComparison.Ordinal))
        {
            return false;
        }

        if (MathematicalTitleKeywordRegex().IsMatch(title))
        {
            return false;
        }

        // Disambiguated people/places/non-maths topics
        if (NonMathsDisambiguatorRegex().IsMatch(title))
        {
            return true;
        }

        // Single-word famous surnames/places that are not mathematical concepts themselves
        if (NonMathsSingleWordNames.Contains(title))
        {
            return true;
        }

        // Single-token Arabic scholar names (e.g. "Al-Bīrūnī", "Al-Uqlidisi", "Al-Ma'mun") except famous maths words
        if (title.StartsWith("Al-", StringComparison.OrdinalIgnoreCase) &&
            !title.Equals("Al-Jabr", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // Multi-word Title-Case proper names without maths keywords are overwhelmingly biographies or non-maths proper nouns
        var words = title.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length is >= 2 and <= 6)
        {
            var significant = 0;
            var allProper = true;
            foreach (var raw in words)
            {
                var w = raw.Trim(',', '.', '(', ')', '"', '\'', '’');
                if (w.Length == 0)
                {
                    continue;
                }

                if (ProperNameParticles.Contains(w))
                {
                    continue;
                }

                significant++;
                // Check if word starts with uppercase (or Arabic prefix like Al-/al-/Ibn)
                if (!char.IsUpper(w[0]) && !w.StartsWith("al-", StringComparison.OrdinalIgnoreCase) && !w.StartsWith("ibn", StringComparison.OrdinalIgnoreCase))
                {
                    allProper = false;
                    break;
                }
            }

            if (allProper && significant >= 2)
            {
                return true;
            }
        }

        return false;
    }

    private static readonly HashSet<string> ProperNameParticles = new(StringComparer.OrdinalIgnoreCase)
    {
        "de", "du", "des", "la", "le", "les", "van", "von", "der", "den", "ten", "ter",
        "da", "di", "del", "della", "of", "the", "and", "ibn", "bin", "bint", "al", "el", "abu", "abū"
    };

    private static readonly HashSet<string> NonMathsSingleWordNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Archimedes", "Euler", "Gauss", "Leibniz", "Newton", "Fermat", "Euclid", "Descartes",
        "Hilbert", "Poincaré", "Riemann", "Cauchy", "Lagrange", "Laplace", "Jacobi", "Galois",
        "Noether", "Cantor", "Gödel", "Turing", "Dirichlet", "Dedekind", "Kronecker", "Weierstrass",
        "Legendre", "Bernoulli", "Pascal", "Pythagoras", "Aristotle", "Plato", "Ptolemy",
        "Copernicus", "Galileo", "Kepler", "Heisenberg", "Einstein", "Bachet", "Viète", "Diophantus",
        "Berlin", "Paris", "London", "Rome", "Athens", "Göttingen", "Cambridge", "Oxford",
        "Basel", "Baghdad", "Cairo", "Prussia", "France", "Germany", "England", "Russia",
        "Greece", "Egypt", "Babylon", "China", "India", "Italy", "Switzerland", "Dice"
    };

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

    [GeneratedRegex(@"^\d+\s+[A-Z]|\((crater|moon|asteroid|planet|lunar crater)\)$|\b(University|College|Institute|Academy|Society|Observatory|Ministry|Parliament|Government|School|Department|Hospital|Museum|Library|Cathedral|Church|Abbey|Prize|Medal|Award|Fellowship|Fellows|Knight|Order of the|Professor|Chair|Emperor|King|Queen|Prince|Duke|Pope|Tsar|Czar|Bishop|Cardinal|President|Prime Minister|War|Revolution|Empire|Kingdom|Republic|Caliphate|City|County|Province|State of|Athens|Moon|Authorial voice|Academic genealogy|people|language|dialect|alphabet|Romanization|Antiquity|Dynasty|Calendar|Politics|Economics|Theology|Philosophy of|Religion|Astronomy|Biology|Chemistry|Medicine|Physics|Optics|Mechanics|Acoustics|Meteorology|Geodesy|Electrostatics|Enthalpy|Angular momentum|Alchemy|Scripture|Candide|Bacillus|Buckling|Black body|Beam expander|Axial precession|free energy|Internal energy|Best of all possible worlds|Dordrecht|Early modern|family|Cogito, ergo sum|of Russia|of France|of England|of Prussia)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NonDomainInstitutionOrTitleRegex();

    [GeneratedRegex(@"\((mathematician|philosopher|physicist|astronomer|scientist|writer|author|historian|politician|bishop|nobleman|lawyer|jurist|bishop|king|emperor|city|town|river|film|novel|journal)\)$", RegexOptions.IgnoreCase)]
    private static partial Regex NonMathsDisambiguatorRegex();

    [GeneratedRegex(@"\b(theorem|lemma|corollary|conjecture|hypothesis|paradox|axiom|postulate|proof|elements|arithmetica|al-jabr|algorism|disquisitiones|principia|introductio|algebra|geometry|calculus|analysis|topology|combinatorics|arithmetic|trigonometry|mathematics|number|prime|integer|rational|real|complex|group|ring|field|module|vector|matrix|matrices|tensor|space|manifold|surface|curve|line|angle|circle|triangle|polygon|polyhedron|graph|tree|set|function|equation|polynomial|formula|series|sequence|integral|derivative|differential|limit|transform|operator|operation|relation|order|lattice|category|functor|sheaf|scheme|variety|homology|cohomology|homotopy|representation|modular|elliptic|invariant|symmetry|metric|measure|probability|statistics|optimization|algorithm|method|problem|program|law|principle|rule|identity|inequality|constant|criterion|distribution|approximation|interpolation|factorization|reciprocity|congruence|divisibility|mean|sum|product|quotient|fraction|root|exponent|logarithm)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MathematicalTitleKeywordRegex();
}
