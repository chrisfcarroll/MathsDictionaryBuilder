using WikiMaths.Models;
using WikiMaths.Roles;

namespace WikiMaths.Ports.Secondary;

/// <summary>
/// Secondary port for semantic content selection over pre-parsed Wikipedia DOM blocks
/// and candidate entity links. Returning null falls back to deterministic extraction.
/// </summary>
public interface IPageContentExtractor
{
    Task<PageContentSelection?> SelectTermBlocksAsync(
        WikipediaPageContent page,
        TermKind kind,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<string>?> FilterPersonDomainLinksAsync(
        WikipediaPageContent page,
        IReadOnlyList<string> candidateTitles,
        CancellationToken cancellationToken = default);
}
