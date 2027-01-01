using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Extraction;

public sealed class FallbackPageContentExtractorAdapter : IPageContentExtractor, IDisposable
{
    private readonly IPageContentExtractor _primary;
    private readonly ILogger _logger;

    public FallbackPageContentExtractorAdapter(IPageContentExtractor primary, ILogger logger)
    {
        _primary = primary;
        _logger = logger;
    }

    public async Task<PageContentSelection?> SelectTermBlocksAsync(
        WikipediaPageContent page,
        TermKind kind,
        IReadOnlyList<WikipediaHtmlParser.DocumentBlock> blocks,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var selection = await _primary.SelectTermBlocksAsync(page, kind, blocks, cancellationToken).ConfigureAwait(false);
            return selection is { HasAnySelection: true } ? selection : null;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                ex,
                "Primary content extractor failed; falling back to deterministic extractor. PageTitle={PageTitle}, PrimaryType={PrimaryType}",
                page.Title,
                _primary.GetType().Name);
            return null;
        }
    }

    public async Task<IReadOnlyList<string>?> FilterPersonDomainLinksAsync(
        WikipediaPageContent page,
        IReadOnlyList<string> candidateTitles,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return await _primary.FilterPersonDomainLinksAsync(page, candidateTitles, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.Warning(
                ex,
                "Primary person-link filter failed; falling back to deterministic filter. PageTitle={PageTitle}, PrimaryType={PrimaryType}",
                page.Title,
                _primary.GetType().Name);
            return null;
        }
    }

    public void Dispose()
    {
        if (_primary is IDisposable d)
        {
            d.Dispose();
        }
    }
}
