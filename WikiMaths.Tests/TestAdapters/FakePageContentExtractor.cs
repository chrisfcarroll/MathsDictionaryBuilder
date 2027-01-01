using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.Tests.TestAdapters;

public sealed class FakePageContentExtractor : IPageContentExtractor
{
    private readonly Dictionary<string, PageContentSelection> _selections = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, IReadOnlyList<string>> _personLinks = new(StringComparer.OrdinalIgnoreCase);

    public void SetSelection(string pageTitle, PageContentSelection selection) =>
        _selections[MathsTerm.NormalizeKey(pageTitle)] = selection;

    public void SetPersonLinks(string pageTitle, IReadOnlyList<string> titles) =>
        _personLinks[MathsTerm.NormalizeKey(pageTitle)] = titles;

    public Task<PageContentSelection?> SelectTermBlocksAsync(
        WikipediaPageContent page,
        TermKind kind,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = MathsTerm.NormalizeKey(page.Title);
        return Task.FromResult(_selections.TryGetValue(key, out var sel) ? sel : null);
    }

    public Task<IReadOnlyList<string>?> FilterPersonDomainLinksAsync(
        WikipediaPageContent page,
        IReadOnlyList<string> candidateTitles,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = MathsTerm.NormalizeKey(page.Title);
        return Task.FromResult(_personLinks.TryGetValue(key, out var links) ? links : null);
    }
}
