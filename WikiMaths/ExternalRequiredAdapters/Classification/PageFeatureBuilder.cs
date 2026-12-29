using System.Text;
using WikiMaths.Models;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

public static class PageFeatureBuilder
{
    public sealed record LabelSpec(PageKind Kind, string ZeroShotLabel, string Description);

    public static IReadOnlyList<LabelSpec> TaxonomyLabels { get; } =
    [
        new(PageKind.MathObject, "mathematical object or structure", "Mathematical noun: set, number, group, ring, field, vector space, manifold, matrix, equation, angle, line."),
        new(PageKind.MathOperation, "mathematical operation, function, or algorithm", "Operation, operator, map, transform, or algorithm acting on objects: binary operation, addition, derivative, Fourier transform."),
        new(PageKind.MathProperty, "mathematical property or adjective", "Unary predicate or adjective of mathematical objects: open, closed, continuous, analytic, compact, abelian, associative, commutative."),
        new(PageKind.MathRelationship, "mathematical relation or ordering", "Relation mapping objects to truth values: equality, partial order, equivalence relation, congruence, isomorphism, divisibility, orthogonality."),
        new(PageKind.MathTheorem, "mathematical theorem, conjecture, or proof", "Statement or result about mathematical terms: theorem, lemma, corollary, conjecture, identity, inequality, named proof."),
        new(PageKind.Area, "branch or area of mathematics", "Field, subfield, or branch of mathematics: number theory, algebra, geometry, algebraic geometry, category theory, numerical analysis."),
        new(PageKind.Person, "mathematician or person", "Biography of a mathematician, logician, or historical figure."),
        new(PageKind.Publication, "mathematical book, treatise, or journal", "Book, treatise, monograph, seminal paper, or academic journal in mathematics."),
        new(PageKind.OtherTopic, "history, philosophy, or general topic of mathematics", "Historical, cultural, philosophical, or educational topic in mathematics: Babylonian mathematics, Ancient Greek mathematics, mathematical rigour."),
        new(PageKind.Irrelevancy, "non-mathematical place, era, or irrelevant topic", "Non-mathematical article: city, country, historical era, language, person unrelated to math, general topic.")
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

        switch (norm.ToLowerInvariant())
        {
            case "object":
            case "mathobject":
            case "mathematicalobject":
                kind = PageKind.MathObject;
                return true;
            case "operation":
            case "mathoperation":
            case "function":
                kind = PageKind.MathOperation;
                return true;
            case "property":
            case "mathproperty":
                kind = PageKind.MathProperty;
                return true;
            case "relationship":
            case "relation":
            case "mathrelationship":
                kind = PageKind.MathRelationship;
                return true;
            case "theorem":
            case "theorems":
            case "maththeorem":
            case "conjecture":
            case "proof":
                kind = PageKind.MathTheorem;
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
                kind = PageKind.Irrelevancy;
                return true;
            default:
                kind = PageKind.Irrelevancy;
                return false;
        }
    }
}
