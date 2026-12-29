using System.Text;
using WikiMaths.Models;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

public static class PageFeatureBuilder
{
    public sealed record LabelSpec(PageKind Kind, string ZeroShotLabel, string Description);

    public static IReadOnlyList<LabelSpec> TaxonomyLabels { get; } =
    [
        new(PageKind.InformalMathsObject, "informal or umbrella mathematical concept", "Umbrella or primitive mathematical noun without a single formal definition or axiom list: number, quantity, shape, space, number line, axiom, theorem (concept), mathematical proof."),
        new(PageKind.DefinedMathsObject, "formally defined mathematical object", "Mathematical noun defined explicitly in terms of simpler objects: prime number, integer, rational number, Diophantine equation, graph of a function, line segment, circle, scheme, matrix."),
        new(PageKind.MathsStructure, "axiomatised mathematical structure or axiom system", "Mathematical structure or axiom system defined by axioms: group, ring, field, vector space, metric space, topological space, natural numbers (Peano axioms), real numbers, set theory (ZFC), Euclid's axioms."),
        new(PageKind.MathsOperation, "mathematical operation, function, or algorithm", "Operation, operator, map, transform, or algorithm acting on objects: binary operation, addition, derivative, Fourier transform."),
        new(PageKind.MathsProperty, "mathematical property or adjective", "Unary predicate or adjective of mathematical objects: open, closed, continuous, analytic, compact, abelian, associative, commutative."),
        new(PageKind.MathsRelationship, "mathematical relation or ordering", "Relation mapping objects to truth values: equality, partial order, equivalence relation, congruence, isomorphism, divisibility, orthogonality, implicit function."),
        new(PageKind.MathsTheorem, "named mathematical theorem, conjecture, or proof", "Specific named statement or proof about mathematical terms: Fermat's Last Theorem, Goldbach's conjecture, Wiles's proof of Fermat's Last Theorem."),
        new(PageKind.Area, "branch or area of mathematics", "Field, subfield, or branch of mathematics: number theory, algebra, geometry, algebraic geometry, category theory, numerical analysis."),
        new(PageKind.Person, "mathematician or person", "Biography of a mathematician, logician, or historical figure."),
        new(PageKind.Publication, "mathematical book, treatise, or journal", "Book, treatise, monograph, seminal paper, or academic journal in mathematics."),
        new(PageKind.OtherTopic, "history, philosophy, or general topic of mathematics", "Historical, cultural, philosophical, or educational topic in mathematics: Babylonian mathematics, Ancient Greek mathematics, mathematical rigour."),
        new(PageKind.Irrelevancy, "non-mathematical place, era, or irrelevant topic", "Non-mathematical article: city, country, historical era, language, person unrelated to maths, general topic.")
    ];

    public static string BuildClassificationText(WikipediaPageContent page, int maxLeadChars = 900)
    {
        var sb = new StringBuilder(1200);
        sb.Append("Title: ").Append(page.Title).Append('\n');

        var shortDesc = WikipediaHtmlParser.ExtractShortDescription(page.HtmlContent);
        if (!string.IsNullOrWhiteSpace(shortDesc))
        {
            sb.Append("Short description: ").Append(shortDesc).Append('\n');
        }

        if (page.Categories.Count > 0)
        {
            sb.Append("Categories: ")
              .Append(string.Join(", ", page.Categories.Take(12).Select(c => c.Replace('_', ' '))))
              .Append('\n');
        }

        var leadHtml = WikipediaHtmlParser.ExtractLeadHtml(page.HtmlContent, page.Sections);
        var leadBlocks = WikipediaHtmlParser.ParseBlocks(leadHtml);
        var lead = string.Join(" ", leadBlocks.Paragraphs.Select(p => p.PlainText));
        if (lead.Length > maxLeadChars)
        {
            lead = lead[..maxLeadChars];
        }

        if (!string.IsNullOrWhiteSpace(lead))
        {
            sb.Append("Lead: ").Append(lead);
        }

        return sb.ToString();
    }

    public static bool TryParsePageKind(string? raw, out PageKind kind)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            kind = PageKind.Irrelevancy;
            return false;
        }

        var norm = raw.Trim().Replace("_", string.Empty).Replace("-", string.Empty).Replace(" ", string.Empty);
        if (Enum.TryParse(norm, ignoreCase: true, out kind))
        {
            return true;
        }

        // Accept both British ("Maths*") and American ("Math*") spellings from external LLMs
        switch (norm.ToLowerInvariant())
        {
            case "informalobject":
            case "informalmathobject":
            case "informalmathsobject":
                kind = PageKind.InformalMathsObject;
                return true;
            case "definedobject":
            case "definedmathobject":
            case "definedmathsobject":
            case "object":
            case "mathobject":
            case "mathsobject":
            case "mathematicalobject":
                kind = PageKind.DefinedMathsObject;
                return true;
            case "structure":
            case "mathstructure":
            case "mathsstructure":
            case "axiomatisedstructure":
            case "axiomatizedstructure":
            case "axiomsystem":
                kind = PageKind.MathsStructure;
                return true;
            case "operation":
            case "mathoperation":
            case "mathsoperation":
            case "function":
                kind = PageKind.MathsOperation;
                return true;
            case "property":
            case "mathproperty":
            case "mathsproperty":
                kind = PageKind.MathsProperty;
                return true;
            case "relationship":
            case "relation":
            case "mathrelationship":
            case "mathsrelationship":
                kind = PageKind.MathsRelationship;
                return true;
            case "theorem":
            case "theorems":
            case "maththeorem":
            case "mathstheorem":
            case "conjecture":
            case "proof":
                kind = PageKind.MathsTheorem;
                return true;
            case "area":
            case "branch":
            case "subfield":
                kind = PageKind.Area;
                return true;
            case "person":
            case "mathematician":
                kind = PageKind.Person;
                return true;
            case "publication":
            case "book":
            case "journal":
                kind = PageKind.Publication;
                return true;
            case "othertopic":
            case "other":
            case "history":
                kind = PageKind.OtherTopic;
                return true;
            case "irrelevancy":
            case "irrelevant":
            case "nonmath":
            case "nonmaths":
                kind = PageKind.Irrelevancy;
                return true;
            default:
                kind = PageKind.Irrelevancy;
                return false;
        }
    }
}
