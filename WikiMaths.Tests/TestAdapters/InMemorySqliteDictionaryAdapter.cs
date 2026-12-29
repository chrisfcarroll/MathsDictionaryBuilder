using Serilog;
using Serilog.Core;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.ExternalRequiredAdapters.Sqlite;

namespace WikiMaths.Tests.TestAdapters;

public sealed class InMemorySqliteDictionaryAdapter : IMathDictionaryStore
{
    private readonly DualSqliteMathDictionaryAdapter _dual;

    public InMemorySqliteDictionaryAdapter(ILogger? logger = null)
    {
        PrimaryStore = SqliteMathDictionaryStore.CreateInMemory($"primary_{Guid.NewGuid():N}");
        SecondaryStore = SqliteMathDictionaryStore.CreateInMemory($"secondary_{Guid.NewGuid():N}");
        _dual = new DualSqliteMathDictionaryAdapter(
            PrimaryStore,
            SecondaryStore,
            PrimaryStore.Location,
            SecondaryStore.Location,
            logger ?? Logger.None);
    }

    public SqliteMathDictionaryStore PrimaryStore { get; }
    public SqliteMathDictionaryStore SecondaryStore { get; }

    public Task InitializeAsync(CancellationToken cancellationToken = default) => _dual.InitializeAsync(cancellationToken);
    public Task UpsertTermAsync(MathTerm term, CancellationToken cancellationToken = default) => _dual.UpsertTermAsync(term, cancellationToken);
    public Task<MathTerm?> GetTermAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetTermAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<MathTerm>> GetAllTermsAsync(CancellationToken cancellationToken = default) => _dual.GetAllTermsAsync(cancellationToken);
    public Task<int> CountTermsAsync(CancellationToken cancellationToken = default) => _dual.CountTermsAsync(cancellationToken);
    public Task UpsertAreaAsync(MathArea area, CancellationToken cancellationToken = default) => _dual.UpsertAreaAsync(area, cancellationToken);
    public Task<MathArea?> GetAreaAsync(string areaKey, CancellationToken cancellationToken = default) => _dual.GetAreaAsync(areaKey, cancellationToken);
    public Task<IReadOnlyList<MathArea>> GetAllAreasAsync(CancellationToken cancellationToken = default) => _dual.GetAllAreasAsync(cancellationToken);
    public Task<int> CountAreasAsync(CancellationToken cancellationToken = default) => _dual.CountAreasAsync(cancellationToken);
    public Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default) => _dual.SaveBookmarkAsync(bookmark, cancellationToken);
    public Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default) => _dual.LoadBookmarkAsync(cancellationToken);
    public Task ClearBookmarkAsync(CancellationToken cancellationToken = default) => _dual.ClearBookmarkAsync(cancellationToken);

    public void Dispose() => _dual.Dispose();
    public ValueTask DisposeAsync() => _dual.DisposeAsync();
}
