using System.Text.RegularExpressions;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

/// <summary>
/// Deterministic zero-dependency classifier mapping Wikipedia pages into the 12-class mathematical taxonomy.
/// Serves both as a standalone classifier and as fallback when a local NN/LLM backend is unavailable.
/// </summary>
public sealed partial class HeuristicPageClassifierAdapter : IPageClassifier
{
    private static readonly HashSet<string> InformalUmbrellaTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Number", "Quantity", "Shape", "Space (mathematics)", "Magnitude (mathematics)",
        "Infinity", "Pattern", "Number line", "Point (geometry)", "Mathematical object",
        "Axiom", "Theorem", "Mathematical proof", "Conjecture", "Lemma (mathematics)",
        "Formula", "Expression (mathematics)", "Variable (mathematics)", "Constant (mathematics)"
    };

    private static readonly HashSet<string> CanonicalAxiomatisedStructureTitles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Set (mathematics)", "Natural number", "Integer", "Rational number", "Real number",
        "Complex number", "Quaternion", "Octonion", "Surreal number", "Hyperreal number",
        "Ordinal number", "Cardinal number", "Group (mathematics)", "Ring (mathematics)",
        "Field (mathematics)", "Vector space", "Metric space", "Topological space",
        "Euclidean space", "Euclidean plane", "Hilbert space", "Banach space",
        "Measure space", "Probability space", "Boolean algebra (structure)", "Lattice (order)",
        "Category (mathematics)", "Peano axioms", "Zermelo–Fraenkel set theory",
        "Lie algebra", "Matroid", "Law of excluded middle"
    };

    private readonly MathsTermClassifier _baseClassifier;
    private readonly MathsTermExtractor _termExtractor;

    public HeuristicPageClassifierAdapter(MathsTermClassifier baseClassifier)
    {
        _baseClassifier = baseClassifier;
        _termExtractor = new MathsTermExtractor(baseClassifier);
    }

    public Task<PageClassification> ClassifyAsync(
        WikipediaPageContent page,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(Classify(page));
    }

    public PageClassification Classify(WikipediaPageContent page)
    {
        ArgumentNullException.ThrowIfNull(page);

        var title = MathsTerm.NormalizeKey(page.Title);
        var shortDesc = !string.IsNullOrWhiteSpace(page.ShortDescription)
            ? page.ShortDescription
            : WikipediaHtmlParser.ExtractShortDescription(page.HtmlContent) ?? string.Empty;
        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var lead = leadBlocks.Paragraphs.Count > 0 ? leadBlocks.Paragraphs[0].PlainText : string.Empty;
        var opening = lead.Length > 450 ? lead[..450] : lead;
        var categories = page.Categories.Select(c => c.Replace('_', ' ')).ToList();

        // High-precision CC0 Wikidata P31/P106 ontology signals when present
        if (page.WikidataOntology is { } wd)
        {
            if (wd.IsHuman)
            {
                return wd.HasMathematicalOccupation || IsMathsPerson(shortDesc, opening, categories)
                    ? new PageClassification(PageKind.Person, 0.98, "Heuristic+Wikidata", "Wikidata P31=Q5 human mathematician")
                    : new PageClassification(PageKind.Irrelevancy, 0.98, "Heuristic+Wikidata", "Wikidata P31=Q5 non-mathematical human");
            }

            if (wd.IsGeographicOrAstronomical)
            {
                return new PageClassification(PageKind.Irrelevancy, 0.98, "Heuristic+Wikidata", "Wikidata geographic or astronomical entity");
            }

            if (wd.IsSoftware && _baseClassifier.HasMathsSignal(title, shortDesc, opening, categories))
            {
                return new PageClassification(PageKind.OtherTopic, 0.95, "Heuristic+Wikidata", "Wikidata P31=Q7397 mathematical software tool");
            }

            if (wd.IsPublicationWork)
            {
                return _baseClassifier.HasMathsSignal(title, shortDesc, opening, categories)
                    ? new PageClassification(PageKind.Publication, 0.96, "Heuristic+Wikidata", "Wikidata publication/written work in mathematics")
                    : new PageClassification(PageKind.Irrelevancy, 0.94, "Heuristic+Wikidata", "Wikidata non-mathematical publication");
            }

            if (wd.IsBranchOfMathematics &&
                !CanonicalAxiomatisedStructureTitles.Contains(title) &&
                !StructureTitleRegex().IsMatch(title) &&
                !IsExplicitOtherMathsTopic(title, opening))
            {
                return new PageClassification(PageKind.Area, 0.97, "Heuristic+Wikidata", "Wikidata P31=Q1936384 branch of mathematics");
            }

            if (wd.IsAxiomaticSystem)
            {
                return new PageClassification(PageKind.AxiomatisedStructure, 0.97, "Heuristic+Wikidata", "Wikidata P31=Q792542 axiomatic system");
            }

            if (wd.IsTheoremOrConjecture &&
                !CanonicalAxiomatisedStructureTitles.Contains(title) &&
                !StructureTitleRegex().IsMatch(title) &&
                !title.Equals("Formal proof", StringComparison.OrdinalIgnoreCase))
            {
                return new PageClassification(PageKind.MathsTheorem, 0.97, "Heuristic+Wikidata", "Wikidata theorem or conjecture");
            }

            if (wd.IsMathematicalProperty &&
                !title.Contains(" space", StringComparison.OrdinalIgnoreCase) &&
                !title.Contains(" group", StringComparison.OrdinalIgnoreCase) &&
                !title.Contains(" game", StringComparison.OrdinalIgnoreCase))
            {
                return new PageClassification(PageKind.MathsProperty, 0.94, "Heuristic+Wikidata", "Wikidata P31=Q3924032 mathematical property");
            }
        }

        if (IsGeographicOrNonMathsEntity(shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.Irrelevancy, 0.96, "Heuristic", "Non-mathematical geographic or general entity");
        }

        if (IsBiography(shortDesc, opening, categories))
        {
            return IsMathsPerson(shortDesc, opening, categories)
                ? new PageClassification(PageKind.Person, 0.95, "Heuristic", "Mathematician biography")
                : new PageClassification(PageKind.Irrelevancy, 0.95, "Heuristic", "Non-mathematical biography");
        }

        if (IsPublication(shortDesc, opening, categories))
        {
            return _baseClassifier.HasMathsSignal(title, shortDesc, opening, categories)
                ? new PageClassification(PageKind.Publication, 0.92, "Heuristic", "Mathematical publication")
                : new PageClassification(PageKind.Irrelevancy, 0.90, "Heuristic", "Non-mathematical publication");
        }

        if (InformalUmbrellaTitles.Contains(title))
        {
            return new PageClassification(PageKind.InformalMathsObject, 0.93, "Heuristic", "Umbrella or primitive mathematical concept");
        }

        // Explicit historical/philosophical/tool titles take precedence over Area; category-based OtherTopic runs after Area
        if (IsExplicitOtherMathsTopic(title, opening) &&
            !CanonicalAxiomatisedStructureTitles.Contains(title) &&
            !StructureTitleRegex().IsMatch(title))
        {
            return new PageClassification(PageKind.OtherTopic, 0.91, "Heuristic", "Historical, philosophical, or methodological topic in mathematics");
        }

        if (!_baseClassifier.HasMathsSignal(title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.Irrelevancy, 0.88, "Heuristic", "No mathematical domain signals");
        }

        if (IsMathsArea(title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.Area, 0.92, "Heuristic", "Branch or subfield of mathematics");
        }

        if (IsMathsRelationship(title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.MathsRelationship, 0.90, "Heuristic", "Mathematical relation or ordering");
        }

        if (IsNamedMathsTheorem(title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.MathsTheorem, 0.93, "Heuristic", "Named mathematical theorem, conjecture, or proof");
        }

        if (IsMathsProperty(title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.MathsProperty, 0.88, "Heuristic", "Mathematical property or adjective");
        }

        if (IsMathsOperation(title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.MathsOperation, 0.89, "Heuristic", "Mathematical operation, operator, or algorithm");
        }

        if (IsAxiomatisedStructure(page, title, shortDesc, opening, categories))
        {
            return new PageClassification(PageKind.AxiomatisedStructure, 0.91, "Heuristic", "Axiomatised mathematical structure, number system, or axiom system");
        }

        // Single shared formal-definition check prevents classifier/extractor contradictions
        if (_termExtractor.HasFormalDefinition(page))
        {
            return new PageClassification(PageKind.DefinedMathsObject, 0.87, "Heuristic", "Formally defined mathematical object");
        }

        // Category-based OtherTopic fallback runs only when the page is not a specific maths area, operation, structure, or formally defined object
        if (IsCategoryOtherMathsTopic(categories))
        {
            return new PageClassification(PageKind.OtherTopic, 0.88, "Heuristic", "Historical, philosophical, or general topic in mathematics");
        }

        return new PageClassification(PageKind.InformalMathsObject, 0.82, "Heuristic", "Informally described mathematical object");
    }

    private bool IsAxiomatisedStructure(
        WikipediaPageContent page,
        string title,
        string shortDesc,
        string opening,
        List<string> categories)
    {
        if (title.Equals("Algebraic structure", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Function (mathematics)", StringComparison.OrdinalIgnoreCase) ||
            SubstructureOrQualifiedObjectTitleRegex().IsMatch(title))
        {
            return false;
        }

        if (CanonicalAxiomatisedStructureTitles.Contains(title) ||
            StructureTitleRegex().IsMatch(title) ||
            StructureShortDescRegex().IsMatch(shortDesc) ||
            StructureLeadRegex().IsMatch(opening))
        {
            return true;
        }

        if (categories.Any(c =>
                c.Contains("Algebraic structures", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Mathematical axioms", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Formal theories", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return _termExtractor.HasDefiningAxioms(page);
    }

    private static bool IsGeographicOrNonMathsEntity(
        string shortDesc,
        string opening,
        List<string> categories)
    {
        if (GeoLeadRegex().IsMatch(opening) || GeoShortDescRegex().IsMatch(shortDesc))
        {
            return true;
        }

        return categories.Any(c =>
            c.Contains("Cities in ", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Capitals in ", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Countries in ", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Populated places", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Port cities", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Historical regions", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Languages of ", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Ethnic groups", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsBiography(string shortDesc, string opening, List<string> categories)
    {
        if (categories.Any(c =>
                c.Contains("births", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("deaths", StringComparison.OrdinalIgnoreCase) ||
                c.Equals("Living people", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("mathematicians", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("logicians", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return PersonShortDescRegex().IsMatch(shortDesc) || PersonLeadRegex().IsMatch(opening);
    }

    private static bool IsMathsPerson(string shortDesc, string opening, List<string> categories)
    {
        if (categories.Any(c =>
                c.Contains("mathematician", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("logician", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("statistician", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Fields Medal", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Abel Prize", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return MathsPersonTextRegex().IsMatch(shortDesc) || MathsPersonTextRegex().IsMatch(opening);
    }

    private static bool IsPublication(string shortDesc, string opening, List<string> categories)
    {
        if (categories.Any(c =>
                c.Contains("Mathematics books", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Mathematical literature", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Mathematics journals", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Scientific journals", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Academic journals", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Books by ", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("treatises", StringComparison.OrdinalIgnoreCase)))
        {
            return true;
        }

        return PublicationShortDescRegex().IsMatch(shortDesc) || PublicationLeadRegex().IsMatch(opening);
    }

    private static bool IsExplicitOtherMathsTopic(string title, string opening) =>
        OtherTopicTitleRegex().IsMatch(title) || OtherTopicLeadRegex().IsMatch(opening);

    private static bool IsCategoryOtherMathsTopic(List<string> categories) =>
        categories.Any(c =>
            c.Contains("History of mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Ancient mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Babylonian mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Ancient Greek mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Philosophy of mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Mathematics education", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Mathematical notation", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Ethnomathematics", StringComparison.OrdinalIgnoreCase));

    private static bool IsMathsArea(string title, string shortDesc, string opening, List<string> categories)
    {
        if (CanonicalAxiomatisedStructureTitles.Contains(title) ||
            StructureTitleRegex().IsMatch(title) ||
            title.Equals("Program analysis", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (AreaLeadRegex().IsMatch(opening) || AreaShortDescRegex().IsMatch(shortDesc))
        {
            return true;
        }

        // Guard "... algebra" against algebraic structures (e.g. Lie algebra, Banach algebra, Heyting algebra, Sigma-algebra)
        if (title.EndsWith(" algebra", StringComparison.OrdinalIgnoreCase) &&
            !StructureObjectLeadRegex().IsMatch(opening))
        {
            return !NamedTheoremTitleRegex().IsMatch(title);
        }

        if (title.EndsWith(" theory", StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" geometry", StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" analysis", StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" topology", StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" calculus", StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" logic", StringComparison.OrdinalIgnoreCase) ||
            title.EndsWith(" mathematics", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Mathematics", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Geometry", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Algebra", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Calculus", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Combinatorics", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Arithmetic", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Trigonometry", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Logic", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Cryptography", StringComparison.OrdinalIgnoreCase) ||
            title.Equals("Analysis of algorithms", StringComparison.OrdinalIgnoreCase))
        {
            return !NamedTheoremTitleRegex().IsMatch(title);
        }

        return categories.Any(c =>
            c.Equals("Areas of mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Equals("Fields of mathematics", StringComparison.OrdinalIgnoreCase) ||
            c.Equals("Subfields of mathematics", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsNamedMathsTheorem(string title, string shortDesc, string opening, List<string> categories)
    {
        if (CanonicalAxiomatisedStructureTitles.Contains(title) ||
            StructureTitleRegex().IsMatch(title) ||
            title.Equals("Formal proof", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("theorem proving", StringComparison.OrdinalIgnoreCase) ||
            title.Contains("theorem prover", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (NamedTheoremTitleRegex().IsMatch(title) || TheoremLeadRegex().IsMatch(opening) || TheoremShortDescRegex().IsMatch(shortDesc))
        {
            return true;
        }

        return categories.Any(c =>
            c.Contains("Theorems", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Conjectures", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Lemmas", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Unsolved problems in mathematics", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsMathsRelationship(string title, string shortDesc, string opening, List<string> categories)
    {
        if (RelationshipTitleRegex().IsMatch(title) || RelationshipLeadRegex().IsMatch(opening) || RelationshipShortDescRegex().IsMatch(shortDesc))
        {
            return true;
        }

        return categories.Any(c =>
            c.Contains("Binary relations", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Equivalence relations", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsMathsProperty(string title, string shortDesc, string opening, List<string> categories)
    {
        if (PropertyLeadRegex().IsMatch(opening) || PropertyShortDescRegex().IsMatch(shortDesc))
        {
            return true;
        }

        if (categories.Any(c =>
                c.Contains("Properties of ", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Topological properties", StringComparison.OrdinalIgnoreCase) ||
                c.Contains("Algebraic properties", StringComparison.OrdinalIgnoreCase)))
        {
            return !title.Contains(" space", StringComparison.OrdinalIgnoreCase) &&
                   !title.Contains(" number", StringComparison.OrdinalIgnoreCase) &&
                   !title.Contains(" group", StringComparison.OrdinalIgnoreCase);
        }

        return PropertyTitleRegex().IsMatch(title);
    }

    private static bool IsMathsOperation(string title, string shortDesc, string opening, List<string> categories)
    {
        if (OperationTitleRegex().IsMatch(title) || OperationLeadRegex().IsMatch(opening) || OperationShortDescRegex().IsMatch(shortDesc))
        {
            return true;
        }

        return categories.Any(c =>
            c.Contains("Binary operations", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Unary operations", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Arithmetic operations", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Integral transforms", StringComparison.OrdinalIgnoreCase) ||
            c.Contains("Mathematical operators", StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"\b(Peano axioms|Zermelo|Fraenkel|ZFC|Hilbert's axioms|Euclid's (axioms|postulates)|Parallel postulate|Kolmogorov axioms|Tarski's axioms|Boolean algebra \(structure\)|Lie algebra|Banach algebra|Heyting algebra|Clifford algebra|Hopf algebra|Sigma-algebra|C\*-algebra|Von Neumann algebra|Associative algebra|Vector space|Metric space|Topological space|Euclidean space|Hilbert space|Banach space|Measure space|Probability space)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StructureTitleRegex();

    [GeneratedRegex(@"\b(Algebraic structure|Mathematical space|Set of axioms|Axiom system|Axiomatic system|Fundamental space of geometry)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StructureShortDescRegex();

    [GeneratedRegex(@"\b(is an algebraic structure\b|are (a set of )?axioms\b|is an axiom system\b|is the fifth postulate\b|is a distinctive axiom\b|is a set .* equipped with .* satisfying .* axioms)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StructureLeadRegex();

    [GeneratedRegex(@"\b(is a (vector space|ring|set|module|monoid|lattice|non-associative|associative|graded|commutative)|is an algebraic structure)\b", RegexOptions.IgnoreCase)]
    private static partial Regex StructureObjectLeadRegex();

    [GeneratedRegex(@"^(Ideal \(ring theory\)|Prime ideal|Maximal ideal|Principal ideal|Subgroup|Normal subgroup|Subring|Subfield|Subspace|Linear subspace|Submodule|Subgraph|Submanifold|Quotient group|Quotient ring|Quotient space|Uncountable set|Countable set|Dense set|Open set|Closed set|Algebraically closed field|Finite group|Abelian group|Cyclic group|Simple group)$", RegexOptions.IgnoreCase)]
    private static partial Regex SubstructureOrQualifiedObjectTitleRegex();

    [GeneratedRegex(@"\b(is a (major )?city|is a town|is a village|is a country|is a sovereign state|is a municipality|is a capital city|is a river|is a mountain|is a region in|is an ancient city|is a historical region)\b", RegexOptions.IgnoreCase)]
    private static partial Regex GeoLeadRegex();

    [GeneratedRegex(@"\b(City in|Capital of|Country in|Town in|Region in|Province of|State in)\b", RegexOptions.IgnoreCase)]
    private static partial Regex GeoShortDescRegex();

    [GeneratedRegex(@"\b(mathematician|logician|statistician|scientist|philosopher|physicist|astronomer|engineer)\b.*\(\d{3,4}", RegexOptions.IgnoreCase)]
    private static partial Regex PersonShortDescRegex();

    [GeneratedRegex(@"\b(was|is)\s+(an?\s+)?([A-Z][a-z]+\s+){0,3}(mathematician|logician|statistician|physicist|philosopher|astronomer|computer scientist|polymath)\b")]
    private static partial Regex PersonLeadRegex();

    [GeneratedRegex(@"\b(mathematician|logician|statistician|geometer|algebraist|number theorist|analyst|topologist)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MathsPersonTextRegex();

    [GeneratedRegex(@"\b(mathematical treatise|mathematics book|book by|work on (mathematics|algebra|geometry|number theory|calculus|logic)|academic journal|scientific journal|mathematics journal|monograph|textbook)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PublicationShortDescRegex();

    [GeneratedRegex(@"\b(is an?\s+(?:[A-Za-z-]+\s+){0,4}(?:mathematical\s+)?(treatise|book|work|monograph|textbook|compendium)\b|is an?\s+(peer-reviewed\s+)?(academic\s+|scientific\s+|mathematics\s+)?journal\b)", RegexOptions.IgnoreCase)]
    private static partial Regex PublicationLeadRegex();

    [GeneratedRegex(@"^(Babylonian|Ancient Greek|Egyptian|Indian|Chinese|Islamic|Medieval|History of|Philosophy of|Foundations of|Construction of |Rigour|Rigor|Mathematical rigour|Mathematical rigor|Mathematics education|Recreational mathematics|Ethnomathematics|Proof assistant|Interactive theorem prover|Formalism|Controversy over)", RegexOptions.IgnoreCase)]
    private static partial Regex OtherTopicTitleRegex();

    [GeneratedRegex(@"\b(refers to the history of|is the history of|is the mathematics (developed|practiced|used) (by|in)|is the branch of philosophy|is the practice of teaching|refers to the standard of|is a software tool to assist)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OtherTopicLeadRegex();

    [GeneratedRegex(@"\b(is (a|the) (major )?(branch|subfield|area|field|part|discipline|subdiscipline) of (mathematics|pure mathematics|applied mathematics|discrete mathematics|algebra|geometry|analysis|number theory|topology|logic|mathematical logic|set theory|combinatorics|statistics|probability|optimization|mathematical optimization|automated reasoning|computer science)|is the study of (algorithms|mathematical structures|formal logic|secure communication)|is a general theory of mathematical structures|is the mathematical study of)\b", RegexOptions.IgnoreCase)]
    private static partial Regex AreaLeadRegex();

    [GeneratedRegex(@"^(Branch|Subfield|Field|Area|Study) of (mathematics|pure mathematics|applied mathematics|algebra|geometry|number theory|analysis|topology|logic|optimization|mathematical optimization|computer science)", RegexOptions.IgnoreCase)]
    private static partial Regex AreaShortDescRegex();

    [GeneratedRegex(@"\b(Theorem|Lemma|Corollary|Conjecture|Hypothesis|Paradox|Inequality|Identity|Proof of|Criterion)\b", RegexOptions.IgnoreCase)]
    private static partial Regex NamedTheoremTitleRegex();

    [GeneratedRegex(@"\b(is a (mathematical )?(theorem|lemma|corollary|conjecture|hypothesis|paradox|identity|inequality)|is a proof (by|of)|is one of the oldest.*unsolved problems|states that)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TheoremLeadRegex();

    [GeneratedRegex(@"\b(Theorem|Conjecture|Unsolved problem|Lemma|Mathematical identity|Mathematical inequality)\b", RegexOptions.IgnoreCase)]
    private static partial Regex TheoremShortDescRegex();

    [GeneratedRegex(@"\b(Equality|Inequality \(mathematics\)|Partial order|Total order|Preorder|Well-order|Equivalence relation|Binary relation|Order relation|Congruence|Isomorphism|Homomorphism|Divisibility|Orthogonality|Subset|Inclusion|Implicit function)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelationshipTitleRegex();

    [GeneratedRegex(@"\b(is a (binary |ternary |n-ary |equivalence |order |partial order |total order |mathematical )?relation\b|is a relationship between|is a binary predicate|is a relation of the form|is a structure-preserving map.*bijective)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelationshipLeadRegex();

    [GeneratedRegex(@"\b(Binary relation|Equivalence relation|Order relation|Mathematical relation|Relation between)\b", RegexOptions.IgnoreCase)]
    private static partial Regex RelationshipShortDescRegex();

    [GeneratedRegex(@"\b(Associative property|Commutative property|Distributive property|Continuity|Compactness|Convexity|Connectedness|Differentiability|Integrability|Analyticity|Linearity|Symmetry|Countability|Convergence)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PropertyTitleRegex();

    [GeneratedRegex(@"\b(is a (mathematical |algebraic |topological |geometric |analytic )?property\b|is a property of (some |a |certain )?(binary operations|functions|sets|spaces|relations|objects))\b", RegexOptions.IgnoreCase)]
    private static partial Regex PropertyLeadRegex();

    [GeneratedRegex(@"^(Mathematical |Algebraic |Topological |Geometric )?property\b", RegexOptions.IgnoreCase)]
    private static partial Regex PropertyShortDescRegex();

    [GeneratedRegex(@"\b(operation|addition|subtraction|multiplication|division|exponentiation|differentiation|integration|derivative|integral|transform|algorithm|composition|convolution|dot product|cross product|inner product|outer product|determinant|projection|negation|conjugation)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationTitleRegex();

    [GeneratedRegex(@"\b(is a (binary |unary |ternary |mathematical |arithmetic |algebraic |set )?operation\b|is an (arithmetic |algebraic |mathematical )?operation\b|is a (linear |differential |integral )?operator\b|is an algorithm\b|is a transform\b|assigns to (any|every|each) (two|pair))\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationLeadRegex();

    [GeneratedRegex(@"^(Mathematical |Arithmetic |Algebraic |Binary |Unary )?(operation|operator|transform|algorithm)\b", RegexOptions.IgnoreCase)]
    private static partial Regex OperationShortDescRegex();
}
