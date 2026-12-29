using Serilog;
using Serilog.Core;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Tests.TestAdapters;

public sealed class InMemorySqliteDictionaryAdapter : IMathsDictionaryStore
{
    private readonly DualSqliteMathsDictionaryAdapter _dual;

    public InMemorySqliteDictionaryAdapter(ILogger? logger = null)
    {
        PrimaryStore = SqliteMathsDictionaryStore.CreateInMemory($"primary_{Guid.NewGuid():N}");
        SecondaryStore = SqliteMathsDictionaryStore.CreateInMemory($"secondary_{Guid.NewGuid():N}");
        _dual = new DualSqliteMathsDictionaryAdapter(
            PrimaryStore,
            SecondaryStore,
            PrimaryStore.Location,
            SecondaryStore.Location,
            logger ?? Logger.None);
    }

    public SqliteMathsDictionaryStore PrimaryStore { get; }
    public SqliteMathsDictionaryStore SecondaryStore { get; }

    public Task InitializeAsync(CancellationToken cancellationToken = default) => _dual.InitializeAsync(cancellationToken);
    public Task UpsertTermAsync(MathsTerm term, CancellationToken cancellationToken = default) => _dual.UpsertTermAsync(term, cancellationToken);
    public Task<MathsTerm?> GetTermAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetTermAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<MathsTerm>> GetAllTermsAsync(CancellationToken cancellationToken = default) => _dual.GetAllTermsAsync(cancellationToken);
    public Task<int> CountTermsAsync(CancellationToken cancellationToken = default) => _dual.CountTermsAsync(cancellationToken);
    public Task UpsertAreaAsync(MathsArea area, CancellationToken cancellationToken = default) => _dual.UpsertAreaAsync(area, cancellationToken);
    public Task<MathsArea?> GetAreaAsync(string areaKey, CancellationToken cancellationToken = default) => _dual.GetAreaAsync(areaKey, cancellationToken);
    public Task<IReadOnlyList<MathsArea>> GetAllAreasAsync(CancellationToken cancellationToken = default) => _dual.GetAllAreasAsync(cancellationToken);
    public Task<int> CountAreasAsync(CancellationToken cancellationToken = default) => _dual.CountAreasAsync(cancellationToken);
    public Task UpsertPersonAsync(MathsPerson person, CancellationToken cancellationToken = default) => _dual.UpsertPersonAsync(person, cancellationToken);
    public Task<MathsPerson?> GetPersonAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetPersonAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<MathsPerson>> GetAllPeopleAsync(CancellationToken cancellationToken = default) => _dual.GetAllPeopleAsync(cancellationToken);
    public Task<int> CountPeopleAsync(CancellationToken cancellationToken = default) => _dual.CountPeopleAsync(cancellationToken);
    public Task UpsertPublicationAsync(MathsPublication publication, CancellationToken cancellationToken = default) => _dual.UpsertPublicationAsync(publication, cancellationToken);
    public Task<MathsPublication?> GetPublicationAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetPublicationAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<MathsPublication>> GetAllPublicationsAsync(CancellationToken cancellationToken = default) => _dual.GetAllPublicationsAsync(cancellationToken);
    public Task<int> CountPublicationsAsync(CancellationToken cancellationToken = default) => _dual.CountPublicationsAsync(cancellationToken);
    public Task UpsertOtherTopicAsync(OtherMathsTopic topic, CancellationToken cancellationToken = default) => _dual.UpsertOtherTopicAsync(topic, cancellationToken);
    public Task<OtherMathsTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetOtherTopicAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<OtherMathsTopic>> GetAllOtherTopicsAsync(CancellationToken cancellationToken = default) => _dual.GetAllOtherTopicsAsync(cancellationToken);
    public Task<int> CountOtherTopicsAsync(CancellationToken cancellationToken = default) => _dual.CountOtherTopicsAsync(cancellationToken);
    public Task UpsertIrrelevancyAsync(IrrelevantPage irrelevancy, CancellationToken cancellationToken = default) => _dual.UpsertIrrelevancyAsync(irrelevancy, cancellationToken);
    public Task<bool> IsIrrelevantAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.IsIrrelevantAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<IrrelevantPage>> GetAllIrrelevanciesAsync(CancellationToken cancellationToken = default) => _dual.GetAllIrrelevanciesAsync(cancellationToken);
    public Task<int> CountIrrelevanciesAsync(CancellationToken cancellationToken = default) => _dual.CountIrrelevanciesAsync(cancellationToken);
    public Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default) => _dual.SaveBookmarkAsync(bookmark, cancellationToken);
    public Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default) => _dual.LoadBookmarkAsync(cancellationToken);
    public Task ClearBookmarkAsync(CancellationToken cancellationToken = default) => _dual.ClearBookmarkAsync(cancellationToken);

    public void Dispose() => _dual.Dispose();
    public ValueTask DisposeAsync() => _dual.DisposeAsync();
}
