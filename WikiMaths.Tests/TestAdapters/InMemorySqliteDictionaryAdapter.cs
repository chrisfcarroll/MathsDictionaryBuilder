using Serilog;
using Serilog.Core;
using WikiMaths.ExternalRequiredAdapters.Sqlite;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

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
    public Task UpsertPersonAsync(MathPerson person, CancellationToken cancellationToken = default) => _dual.UpsertPersonAsync(person, cancellationToken);
    public Task<MathPerson?> GetPersonAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetPersonAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<MathPerson>> GetAllPeopleAsync(CancellationToken cancellationToken = default) => _dual.GetAllPeopleAsync(cancellationToken);
    public Task<int> CountPeopleAsync(CancellationToken cancellationToken = default) => _dual.CountPeopleAsync(cancellationToken);
    public Task UpsertPublicationAsync(MathPublication publication, CancellationToken cancellationToken = default) => _dual.UpsertPublicationAsync(publication, cancellationToken);
    public Task<MathPublication?> GetPublicationAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetPublicationAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<MathPublication>> GetAllPublicationsAsync(CancellationToken cancellationToken = default) => _dual.GetAllPublicationsAsync(cancellationToken);
    public Task<int> CountPublicationsAsync(CancellationToken cancellationToken = default) => _dual.CountPublicationsAsync(cancellationToken);
    public Task UpsertOtherTopicAsync(OtherMathTopic topic, CancellationToken cancellationToken = default) => _dual.UpsertOtherTopicAsync(topic, cancellationToken);
    public Task<OtherMathTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken cancellationToken = default) => _dual.GetOtherTopicAsync(pageTitle, cancellationToken);
    public Task<IReadOnlyList<OtherMathTopic>> GetAllOtherTopicsAsync(CancellationToken cancellationToken = default) => _dual.GetAllOtherTopicsAsync(cancellationToken);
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
