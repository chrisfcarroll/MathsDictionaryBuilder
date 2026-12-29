namespace WikiMaths.Models;

public enum SeedKind
{
    AreaList = 0,
    Area = 1,
    Term = 2
}

public sealed record SeedPageFragment(
    string PageTitle,
    string? SectionAnchor,
    SeedKind Kind = SeedKind.AreaList)
{
    public static SeedPageFragment DefaultAreasOfMathematics =>
        new("Mathematics", "Areas_of_mathematics", SeedKind.AreaList);

    public string FragmentKey => string.IsNullOrWhiteSpace(SectionAnchor)
        ? MathsTerm.NormalizeKey(PageTitle)
        : $"{MathsTerm.NormalizeKey(PageTitle)}#{SectionAnchor}";

    public static SeedPageFragment Parse(string input, SeedKind defaultKind = SeedKind.AreaList)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        var trimmed = input.Trim();

        const string wikiPrefix = "/wiki/";
        var wikiIdx = trimmed.IndexOf(wikiPrefix, StringComparison.OrdinalIgnoreCase);
        if (wikiIdx >= 0)
        {
            trimmed = trimmed[(wikiIdx + wikiPrefix.Length)..];
        }

        string page;
        string? anchor = null;
        var hashIdx = trimmed.IndexOf('#');
        if (hashIdx >= 0)
        {
            page = trimmed[..hashIdx];
            anchor = trimmed[(hashIdx + 1)..];
            if (string.IsNullOrWhiteSpace(anchor))
            {
                anchor = null;
            }
        }
        else
        {
            page = trimmed;
        }

        var normalizedPage = MathsTerm.NormalizeKey(page);
        return new SeedPageFragment(normalizedPage, anchor, defaultKind);
    }
}
