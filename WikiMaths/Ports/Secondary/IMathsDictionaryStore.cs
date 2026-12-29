using WikiMaths.Models;

namespace WikiMaths.Ports.Secondary;

public interface IMathsDictionaryStore : IAsyncDisposable, IDisposable
{
    Task InitializeAsync(CancellationToken cancellationToken = default);

    Task UpsertTermAsync(MathsTerm term, CancellationToken cancellationToken = default);
    Task<MathsTerm?> GetTermAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MathsTerm>> GetAllTermsAsync(CancellationToken cancellationToken = default);
    Task<int> CountTermsAsync(CancellationToken cancellationToken = default);

    Task UpsertAreaAsync(MathsArea area, CancellationToken cancellationToken = default);
    Task<MathsArea?> GetAreaAsync(string areaKey, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MathsArea>> GetAllAreasAsync(CancellationToken cancellationToken = default);
    Task<int> CountAreasAsync(CancellationToken cancellationToken = default);

    Task UpsertPersonAsync(MathsPerson person, CancellationToken cancellationToken = default);
    Task<MathsPerson?> GetPersonAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MathsPerson>> GetAllPeopleAsync(CancellationToken cancellationToken = default);
    Task<int> CountPeopleAsync(CancellationToken cancellationToken = default);

    Task UpsertPublicationAsync(MathsPublication publication, CancellationToken cancellationToken = default);
    Task<MathsPublication?> GetPublicationAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MathsPublication>> GetAllPublicationsAsync(CancellationToken cancellationToken = default);
    Task<int> CountPublicationsAsync(CancellationToken cancellationToken = default);

    Task UpsertOtherTopicAsync(OtherMathsTopic topic, CancellationToken cancellationToken = default);
    Task<OtherMathsTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OtherMathsTopic>> GetAllOtherTopicsAsync(CancellationToken cancellationToken = default);
    Task<int> CountOtherTopicsAsync(CancellationToken cancellationToken = default);

    Task UpsertIrrelevancyAsync(IrrelevantPage irrelevancy, CancellationToken cancellationToken = default);
    Task<bool> IsIrrelevantAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<IrrelevantPage>> GetAllIrrelevanciesAsync(CancellationToken cancellationToken = default);
    Task<int> CountIrrelevanciesAsync(CancellationToken cancellationToken = default);

    Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default);
    Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default);
    Task ClearBookmarkAsync(CancellationToken cancellationToken = default);
}
