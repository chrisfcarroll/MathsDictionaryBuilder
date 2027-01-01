using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Extraction;

public sealed class DeterministicPageContentExtractorAdapter : IPageContentExtractor
{
    public Task<PageContentSelection?> SelectTermBlocksAsync(
        WikipediaPageContent page,
        TermKind kind,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<PageContentSelection?>(null);
    }

    public Task<IReadOnlyList<string>?> FilterPersonDomainLinksAsync(
        WikipediaPageContent page,
        IReadOnlyList<string> candidateTitles,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<IReadOnlyList<string>?>(null);
    }
}
