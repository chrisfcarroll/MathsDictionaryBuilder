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

    Task UpsertPersonAsync(MathPerson person, CancellationToken cancellationToken = default);
    Task<MathPerson?> GetPersonAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MathPerson>> GetAllPeopleAsync(CancellationToken cancellationToken = default);
    Task<int> CountPeopleAsync(CancellationToken cancellationToken = default);

    Task UpsertPublicationAsync(MathPublication publication, CancellationToken cancellationToken = default);
    Task<MathPublication?> GetPublicationAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MathPublication>> GetAllPublicationsAsync(CancellationToken cancellationToken = default);
    Task<int> CountPublicationsAsync(CancellationToken cancellationToken = default);

    Task UpsertOtherTopicAsync(OtherMathTopic topic, CancellationToken cancellationToken = default);
    Task<OtherMathTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<OtherMathTopic>> GetAllOtherTopicsAsync(CancellationToken cancellationToken = default);
    Task<int> CountOtherTopicsAsync(CancellationToken cancellationToken = default);

    Task UpsertIrrelevancyAsync(IrrelevantPage irrelevancy, CancellationToken cancellationToken = default);
    Task<bool> IsIrrelevantAsync(string pageTitle, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<IrrelevantPage>> GetAllIrrelevanciesAsync(CancellationToken cancellationToken = default);
    Task<int> CountIrrelevanciesAsync(CancellationToken cancellationToken = default);

    Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default);
    Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default);
    Task ClearBookmarkAsync(CancellationToken cancellationToken = default);
}
