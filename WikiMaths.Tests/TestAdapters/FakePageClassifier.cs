using WikiMaths.ExternalRequiredAdapters.Classification;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.Tests.TestAdapters;

public sealed class FakePageClassifier : IPageClassifier
{
    private readonly Dictionary<string, PageClassification> _overrides = new(StringComparer.OrdinalIgnoreCase);
    private readonly HeuristicPageClassifierAdapter _defaultClassifier = new(new MathsTermClassifier());
    private readonly List<string> _classifiedTitles = [];

    public IReadOnlyList<string> ClassifiedTitles => _classifiedTitles;

    public FakePageClassifier WithClassification(string pageTitle, PageKind kind, double confidence = 0.99, string? reason = null)
    {
        _overrides[MathsTerm.NormalizeKey(pageTitle)] = new PageClassification(kind, confidence, "FakeClassifier", reason);
        return this;
    }

    public Task<PageClassification> ClassifyAsync(
        WikipediaPageContent page,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var key = MathsTerm.NormalizeKey(page.Title);
        _classifiedTitles.Add(key);

        if (_overrides.TryGetValue(key, out var custom))
        {
            return Task.FromResult(custom);
        }

        return _defaultClassifier.ClassifyAsync(page, cancellationToken);
    }
}
