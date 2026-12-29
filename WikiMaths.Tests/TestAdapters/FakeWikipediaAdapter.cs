using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;

namespace WikiMaths.Tests.TestAdapters;

public sealed class FakeWikipediaAdapter : IWikipediaGateway
{
    private readonly Dictionary<string, WikipediaPageContent> _pages = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _failingTitles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _fetchedTitles = [];
    private readonly List<WikipediaCredentials> _authenticatedCredentials = [];

    public IReadOnlyList<string> FetchedTitles => _fetchedTitles;
    public IReadOnlyList<WikipediaCredentials> AuthenticatedCredentials => _authenticatedCredentials;

    public static FakeWikipediaAdapter LoadAllRealFixtures()
    {
        var adapter = new FakeWikipediaAdapter();
        var fixturesDir = Path.Combine(AppContext.BaseDirectory, "Fixtures");
        if (!Directory.Exists(fixturesDir))
        {
            throw new DirectoryNotFoundException($"Wikipedia fixture directory not found at '{fixturesDir}'.");
        }

        foreach (var file in Directory.GetFiles(fixturesDir, "*.json"))
        {
            var json = File.ReadAllText(file);
            var fallbackTitle = Path.GetFileNameWithoutExtension(file).Replace('_', ' ');
            var parsed = WikipediaApiAdapter.ParseMediaWikiJson(json, fallbackTitle);
            if (parsed is not null)
            {
                adapter.AddPage(parsed);
            }
        }

        // Common plural / redirect aliases seen in Wikipedia links
        if (adapter.TryGet("Prime number", out var prime))
        {
            adapter.AddAlias("Prime numbers", prime);
        }

        if (adapter.TryGet("Set (mathematics)", out var setPage))
        {
            adapter.AddAlias("Set", setPage);
        }

        if (adapter.TryGet("Group (mathematics)", out var groupPage))
        {
            adapter.AddAlias("Group", groupPage);
        }

        if (adapter.TryGet("Ring (mathematics)", out var ringPage))
        {
            adapter.AddAlias("Ring", ringPage);
        }

        if (adapter.TryGet("Field (mathematics)", out var fieldPage))
        {
            adapter.AddAlias("Field", fieldPage);
        }

        return adapter;
    }

    public void AddPage(WikipediaPageContent page)
    {
        _pages[MathsTerm.NormalizeKey(page.Title)] = page;
    }

    public void AddAlias(string aliasTitle, WikipediaPageContent target)
    {
        _pages[MathsTerm.NormalizeKey(aliasTitle)] = target;
    }

    public void ThrowOnPage(string title)
    {
        _failingTitles.Add(MathsTerm.NormalizeKey(title));
    }

    public bool TryGet(string title, out WikipediaPageContent page) =>
        _pages.TryGetValue(MathsTerm.NormalizeKey(title), out page!);

    public WikipediaPageContent GetRequiredFixture(string title)
    {
        var key = MathsTerm.NormalizeKey(title);
        if (!_pages.TryGetValue(key, out var page))
        {
            throw new KeyNotFoundException($"Fixture page '{title}' not loaded.");
        }

        return page;
    }

    public Task AuthenticateAsync(WikipediaCredentials credentials, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _authenticatedCredentials.Add(credentials);
        return Task.CompletedTask;
    }

    public Task<WikipediaPageContent?> FetchPageAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var norm = MathsTerm.NormalizeKey(pageTitle);
        _fetchedTitles.Add(norm);

        if (_failingTitles.Contains(norm))
        {
            throw new HttpRequestException($"Simulated network error fetching '{norm}'.");
        }

        return Task.FromResult(_pages.TryGetValue(norm, out var page) ? page : null);
    }
}
