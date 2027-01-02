using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Tests.TestAdapters;

public sealed class FakeWikidataOntologyGateway : IWikidataOntologyGateway
{
    private readonly Dictionary<string, WikidataEntityOntology> _byQid = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, WikidataEntityOntology> _byTitle = new(StringComparer.OrdinalIgnoreCase);

    public int QidBatchCalls { get; private set; }
    public int TitleBatchCalls { get; private set; }

    public void Add(string wikipediaTitle, WikidataEntityOntology ontology)
    {
        _byQid[ontology.Qid] = ontology;
        _byTitle[MathsTerm.NormalizeKey(wikipediaTitle)] = ontology;
    }

    public Task<IReadOnlyDictionary<string, WikidataEntityOntology>> FetchByQidsAsync(
        IReadOnlyList<string> qids,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        QidBatchCalls++;
        var result = new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);
        foreach (var q in qids)
        {
            if (_byQid.TryGetValue(q, out var ont))
            {
                result[q] = ont;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, WikidataEntityOntology>>(result);
    }

    public Task<IReadOnlyDictionary<string, WikidataEntityOntology>> FetchByWikipediaTitlesAsync(
        IReadOnlyList<string> wikipediaTitles,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        TitleBatchCalls++;
        var result = new Dictionary<string, WikidataEntityOntology>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in wikipediaTitles)
        {
            var norm = MathsTerm.NormalizeKey(t);
            if (_byTitle.TryGetValue(norm, out var ont))
            {
                result[norm] = ont;
            }
        }

        return Task.FromResult<IReadOnlyDictionary<string, WikidataEntityOntology>>(result);
    }
}
