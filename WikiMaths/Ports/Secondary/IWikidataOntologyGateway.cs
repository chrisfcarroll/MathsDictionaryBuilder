using WikiMaths.Models;

namespace WikiMaths.Ports.Secondary;

/// <summary>
/// Optional secondary port querying CC0 Wikidata ontology claims (<c>P31</c>, <c>P279</c>, <c>P106</c>)
/// to ground page classification and <c>person_relations</c> link filtering.
/// </summary>
public interface IWikidataOntologyGateway
{
    Task<IReadOnlyDictionary<string, WikidataEntityOntology>> FetchByQidsAsync(
        IReadOnlyList<string> qids,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, WikidataEntityOntology>> FetchByWikipediaTitlesAsync(
        IReadOnlyList<string> wikipediaTitles,
        CancellationToken cancellationToken = default);
}
