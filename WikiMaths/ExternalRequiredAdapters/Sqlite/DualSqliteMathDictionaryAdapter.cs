using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Sqlite;

/// <summary>
/// Replicates every write to two separate SQLite databases; reads prefer primary and fall back to secondary on failure.
/// </summary>
public sealed class DualSqliteMathDictionaryAdapter : IMathDictionaryStore
{
    private readonly IMathDictionaryStore _primary;
    private readonly IMathDictionaryStore _secondary;
    private readonly string _primaryLocation;
    private readonly string _secondaryLocation;
    private readonly ILogger _logger;

    public DualSqliteMathDictionaryAdapter(
        string primaryDatabaseFilePath,
        string secondaryDatabaseFilePath,
        ILogger logger)
        : this(
            new SqliteMathDictionaryStore(primaryDatabaseFilePath),
            new SqliteMathDictionaryStore(secondaryDatabaseFilePath),
            primaryDatabaseFilePath,
            secondaryDatabaseFilePath,
            logger)
    {
        if (string.Equals(
                Path.GetFullPath(primaryDatabaseFilePath),
                Path.GetFullPath(secondaryDatabaseFilePath),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException(
                $"Primary and secondary SQLite databases must reside in two separate locations, but both resolved to '{Path.GetFullPath(primaryDatabaseFilePath)}'.");
        }
    }

    public DualSqliteMathDictionaryAdapter(
        IMathDictionaryStore primary,
        IMathDictionaryStore secondary,
        string primaryLocation,
        string secondaryLocation,
        ILogger logger)
    {
        _primary = primary;
        _secondary = secondary;
        _primaryLocation = primaryLocation;
        _secondaryLocation = secondaryLocation;
        _logger = logger;
    }

    public string PrimaryLocation => _primaryLocation;
    public string SecondaryLocation => _secondaryLocation;

    public Task InitializeAsync(CancellationToken cancellationToken = default) =>
        WriteToBothAsync("Initialize", "schema", s => s.InitializeAsync(cancellationToken));

    public Task UpsertTermAsync(MathTerm term, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("UpsertTerm", term.PageTitle, s => s.UpsertTermAsync(term, cancellationToken));

    public Task<MathTerm?> GetTermAsync(string pageTitle, CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetTerm", pageTitle, s => s.GetTermAsync(pageTitle, cancellationToken));

    public Task<IReadOnlyList<MathTerm>> GetAllTermsAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetAllTerms", "*", s => s.GetAllTermsAsync(cancellationToken));

    public Task<int> CountTermsAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("CountTerms", "*", s => s.CountTermsAsync(cancellationToken));

    public Task UpsertAreaAsync(MathArea area, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("UpsertArea", area.Key, s => s.UpsertAreaAsync(area, cancellationToken));

    public Task<MathArea?> GetAreaAsync(string areaKey, CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetArea", areaKey, s => s.GetAreaAsync(areaKey, cancellationToken));

    public Task<IReadOnlyList<MathArea>> GetAllAreasAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetAllAreas", "*", s => s.GetAllAreasAsync(cancellationToken));

    public Task<int> CountAreasAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("CountAreas", "*", s => s.CountAreasAsync(cancellationToken));

    public Task UpsertPersonAsync(MathPerson person, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("UpsertPerson", person.PageTitle, s => s.UpsertPersonAsync(person, cancellationToken));

    public Task<MathPerson?> GetPersonAsync(string pageTitle, CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetPerson", pageTitle, s => s.GetPersonAsync(pageTitle, cancellationToken));

    public Task<IReadOnlyList<MathPerson>> GetAllPeopleAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetAllPeople", "*", s => s.GetAllPeopleAsync(cancellationToken));

    public Task<int> CountPeopleAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("CountPeople", "*", s => s.CountPeopleAsync(cancellationToken));

    public Task UpsertPublicationAsync(MathPublication publication, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("UpsertPublication", publication.PageTitle, s => s.UpsertPublicationAsync(publication, cancellationToken));

    public Task<MathPublication?> GetPublicationAsync(string pageTitle, CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetPublication", pageTitle, s => s.GetPublicationAsync(pageTitle, cancellationToken));

    public Task<IReadOnlyList<MathPublication>> GetAllPublicationsAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetAllPublications", "*", s => s.GetAllPublicationsAsync(cancellationToken));

    public Task<int> CountPublicationsAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("CountPublications", "*", s => s.CountPublicationsAsync(cancellationToken));

    public Task UpsertOtherTopicAsync(OtherMathTopic topic, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("UpsertOtherTopic", topic.PageTitle, s => s.UpsertOtherTopicAsync(topic, cancellationToken));

    public Task<OtherMathTopic?> GetOtherTopicAsync(string pageTitle, CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetOtherTopic", pageTitle, s => s.GetOtherTopicAsync(pageTitle, cancellationToken));

    public Task<IReadOnlyList<OtherMathTopic>> GetAllOtherTopicsAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetAllOtherTopics", "*", s => s.GetAllOtherTopicsAsync(cancellationToken));

    public Task<int> CountOtherTopicsAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("CountOtherTopics", "*", s => s.CountOtherTopicsAsync(cancellationToken));

    public Task UpsertIrrelevancyAsync(IrrelevantPage irrelevancy, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("UpsertIrrelevancy", irrelevancy.PageTitle, s => s.UpsertIrrelevancyAsync(irrelevancy, cancellationToken));

    public Task<bool> IsIrrelevantAsync(string pageTitle, CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("IsIrrelevant", pageTitle, s => s.IsIrrelevantAsync(pageTitle, cancellationToken));

    public Task<IReadOnlyList<IrrelevantPage>> GetAllIrrelevanciesAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("GetAllIrrelevancies", "*", s => s.GetAllIrrelevanciesAsync(cancellationToken));

    public Task<int> CountIrrelevanciesAsync(CancellationToken cancellationToken = default) =>
        ReadWithFallbackAsync("CountIrrelevancies", "*", s => s.CountIrrelevanciesAsync(cancellationToken));

    public Task SaveBookmarkAsync(CrawlBookmark bookmark, CancellationToken cancellationToken = default) =>
        WriteToBothAsync("SaveBookmark", bookmark.RunId, s => s.SaveBookmarkAsync(bookmark, cancellationToken));

    public async Task<CrawlBookmark?> LoadBookmarkAsync(CancellationToken cancellationToken = default)
    {
        var primaryBookmark = await ReadWithFallbackAsync(
            "LoadBookmark",
            "bookmark",
            s => s.LoadBookmarkAsync(cancellationToken)).ConfigureAwait(false);

        if (primaryBookmark is not null)
        {
            return primaryBookmark;
        }

        // If primary had no bookmark yet (e.g., fresh file), check secondary in case of recovery
        try
        {
            return await _secondary.LoadBookmarkAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.Warning(
                ex,
                "Secondary SQLite database failed during bookmark recovery check. SecondaryPath={SecondaryPath}",
                _secondaryLocation);
            return null;
        }
    }

    public Task ClearBookmarkAsync(CancellationToken cancellationToken = default) =>
        WriteToBothAsync("ClearBookmark", "bookmark", s => s.ClearBookmarkAsync(cancellationToken));

    private async Task WriteToBothAsync(
        string operation,
        string entityKey,
        Func<IMathDictionaryStore, Task> action)
    {
        Exception? primaryEx = null;
        Exception? secondaryEx = null;

        try
        {
            await action(_primary).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            primaryEx = ex;
            _logger.Error(
                ex,
                "Primary SQLite database write failed. Operation={Operation}, EntityKey={EntityKey}, PrimaryPath={PrimaryPath}, SecondaryPath={SecondaryPath}",
                operation,
                entityKey,
                _primaryLocation,
                _secondaryLocation);
        }

        try
        {
            await action(_secondary).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            secondaryEx = ex;
            _logger.Error(
                ex,
                "Secondary SQLite database write failed. Operation={Operation}, EntityKey={EntityKey}, PrimaryPath={PrimaryPath}, SecondaryPath={SecondaryPath}",
                operation,
                entityKey,
                _primaryLocation,
                _secondaryLocation);
        }

        if (primaryEx is not null && secondaryEx is not null)
        {
            throw new AggregateException(
                $"Both SQLite databases failed during {operation} for '{entityKey}'.",
                primaryEx,
                secondaryEx);
        }

        if (primaryEx is not null)
        {
            throw primaryEx;
        }

        if (secondaryEx is not null)
        {
            throw secondaryEx;
        }
    }

    private async Task<T> ReadWithFallbackAsync<T>(
        string operation,
        string entityKey,
        Func<IMathDictionaryStore, Task<T>> action)
    {
        try
        {
            return await action(_primary).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.Warning(
                ex,
                "Primary SQLite database read failed; falling back to secondary database. Operation={Operation}, EntityKey={EntityKey}, PrimaryPath={PrimaryPath}, SecondaryPath={SecondaryPath}",
                operation,
                entityKey,
                _primaryLocation,
                _secondaryLocation);

            return await action(_secondary).ConfigureAwait(false);
        }
    }

    public void Dispose()
    {
        _primary.Dispose();
        _secondary.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await _primary.DisposeAsync().ConfigureAwait(false);
        await _secondary.DisposeAsync().ConfigureAwait(false);
    }
}
