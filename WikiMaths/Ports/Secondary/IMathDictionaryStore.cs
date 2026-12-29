using WikiMaths.Models;

namespace WikiMaths.Ports.Secondary;

public interface IMathDictionaryStore : IAsyncDisposable, IDisposable
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task UpsertTermAsync(MathTerm term, CancellationToken cancellationToken = default);

    Task<MathTerm?> GetTermAsync(string pageTitle, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MathTerm>> GetAllTermsAsync(CancellationToken cancellationToken = default);

    Task<int> CountTermsAsync(CancellationToken cancellationToken = default);

    Task UpsertAreaAsync(MathArea area, CancellationToken cancellationToken = default);

    Task<MathArea?> GetAreaAsync(string areaKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<MathArea>> GetAllAreasAsync(CancellationToken cancellationToken = default);

    Task<int> CountAreasAsync(CancellationToken cancellationToken = default);

    Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default);

    Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default);

    Task ClearBookmarkAsync(CancellationToken cancellationToken = default);
}
