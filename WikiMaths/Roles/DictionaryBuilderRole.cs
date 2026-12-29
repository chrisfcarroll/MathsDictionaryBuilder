using System.Diagnostics;
using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Primary;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Roles;

public sealed class DictionaryBuilderRole : IDictionaryBuilder
{
    public const string LifecycleSourceContext = "WikiMaths.Lifecycle";

    private readonly IWikipediaGateway _wikipedia;
    private readonly IMathDictionaryStore _store;
    private readonly IRateLimiter _rateLimiter;
    private readonly IProgressObserver _progressObserver;
    private readonly MathAreaExtractor _areaExtractor;
    private readonly MathTermExtractor _termExtractor;
    private readonly MathTermClassifier _classifier;
    private readonly ILogger _logger;
    private readonly ILogger _lifecycleLogger;

    public DictionaryBuilderRole(
        IWikipediaGateway wikipedia,
        IMathDictionaryStore store,
        IRateLimiter rateLimiter,
        IProgressObserver progressObserver,
        MathAreaExtractor areaExtractor,
        MathTermExtractor termExtractor,
        MathTermClassifier classifier,
        ILogger logger)
    {
        _wikipedia = wikipedia;
        _store = store;
        _rateLimiter = rateLimiter;
        _progressObserver = progressObserver;
        _areaExtractor = areaExtractor;
        _termExtractor = termExtractor;
        _classifier = classifier;
        _logger = logger;
        _lifecycleLogger = logger.ForContext("SourceContext", LifecycleSourceContext);
    }

    public async Task<DictionaryBuildSummary> BuildAsync(
        DictionaryBuildOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);

        var sw = Stopwatch.StartNew();
        await _store.InitializeAsync(cancellationToken).ConfigureAwait(false);

        if (options.Credentials.HasCredentials)
        {
            await _wikipedia.AuthenticateAsync(options.Credentials, cancellationToken).ConfigureAwait(false);
        }

        CrawlBookmark bookmark;
        var wasResumed = false;

        if (options.ResetBookmark)
        {
            await _store.ClearBookmarkAsync(cancellationToken).ConfigureAwait(false);
            bookmark = CreateInitialBookmark(options.Seeds);
        }
        else
        {
            var existing = await _store.LoadBookmarkAsync(cancellationToken).ConfigureAwait(false);
            if (existing is not null && existing.IsInitialized)
            {
                bookmark = existing;
                wasResumed = true;
            }
            else
            {
                bookmark = CreateInitialBookmark(options.Seeds);
            }
        }

        var seedsSummary = string.Join(", ", options.Seeds.Select(s => s.FragmentKey));
        if (wasResumed)
        {
            _lifecycleLogger.Information(
                "WikiMaths restarting/resuming from bookmark. RunId={RunId}, CompletedAreas={CompletedAreas}, CompletedTerms={CompletedTerms}, PendingSeeds={PendingSeeds}, PendingTerms={PendingTerms}",
                bookmark.RunId,
                bookmark.CompletedAreas.Count,
                bookmark.CompletedTerms.Count,
                bookmark.PendingSeeds.Count,
                bookmark.PendingTerms.Count);
        }
        else
        {
            _lifecycleLogger.Information(
                "WikiMaths starting dictionary build. RunId={RunId}, Seeds={Seeds}, MaxTerms={MaxTerms}, MaxDepth={MaxDepth}",
                bookmark.RunId,
                seedsSummary,
                options.MaxTerms,
                options.MaxDepth);
            await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
        }

        var wasCancelled = false;
        var termsProcessedThisRun = 0;
        var activeItems = new List<string>();

        void EmitProgress(string status)
        {
            _progressObserver.OnProgress(new ScrapeProgressSnapshot(
                Status: status,
                AreasCovered: bookmark.CompletedAreas.Count,
                QueuedAreas: bookmark.PendingSeeds.Count,
                TermsCovered: bookmark.CompletedTerms.Count,
                QueuedTerms: bookmark.PendingTerms.Count,
                CurrentlyScrapingTerms: [.. activeItems],
                LastSavedTitle: bookmark.LastSavedTitle,
                Elapsed: sw.Elapsed));
        }

        EmitProgress(wasResumed ? "Resuming" : "Starting");

        try
        {
            while (bookmark.PendingSeeds.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var seed = bookmark.PendingSeeds[0];
                bookmark.CurrentItem = seed.FragmentKey;
                activeItems.Clear();
                activeItems.Add(seed.FragmentKey);
                EmitProgress("Running");

                WikipediaPageContent? page;
                try
                {
                    await _rateLimiter.WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
                    page = await _wikipedia.FetchPageAsync(seed.PageTitle, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Error(
                        ex,
                        "Failed fetching seed page fragment. RunId={RunId}, PageTitle={PageTitle}, SectionAnchor={SectionAnchor}, SeedKind={SeedKind}, CompletedAreas={CompletedAreas}, CompletedTerms={CompletedTerms}",
                        bookmark.RunId,
                        seed.PageTitle,
                        seed.SectionAnchor,
                        seed.Kind,
                        bookmark.CompletedAreas.Count,
                        bookmark.CompletedTerms.Count);
                    bookmark.PendingSeeds.RemoveAt(0);
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (page is null)
                {
                    _logger.Warning(
                        "Seed Wikipedia page not found. RunId={RunId}, PageTitle={PageTitle}, SectionAnchor={SectionAnchor}, SeedKind={SeedKind}",
                        bookmark.RunId,
                        seed.PageTitle,
                        seed.SectionAnchor,
                        seed.Kind);
                    bookmark.PendingSeeds.RemoveAt(0);
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (seed.Kind == SeedKind.Term)
                {
                    EnqueueTermIfNew(bookmark, new TermWorkItem(page.Title, null, 0));
                }
                else
                {
                    var areas = _areaExtractor.ExtractAreasFromSection(page, seed.SectionAnchor);
                    if (areas.Count == 0)
                    {
                        _logger.Warning(
                            "No mathematical areas extracted from seed fragment. RunId={RunId}, PageTitle={PageTitle}, SectionAnchor={SectionAnchor}, SectionCount={SectionCount}",
                            bookmark.RunId,
                            seed.PageTitle,
                            seed.SectionAnchor,
                            page.Sections.Count);
                    }

                    foreach (var area in areas)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        await _store.UpsertAreaAsync(area, cancellationToken).ConfigureAwait(false);
                        bookmark.CompletedAreas.Add(area.Key);
                        bookmark.LastSavedTitle = area.Name;

                        foreach (var termTitle in area.BaseTerms)
                        {
                            EnqueueTermIfNew(bookmark, new TermWorkItem(termTitle, area.Name, 0));
                        }
                    }
                }

                bookmark.PendingSeeds.RemoveAt(0);
                bookmark.CurrentItem = null;
                bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                EmitProgress("Running");
            }

            while (bookmark.PendingTerms.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (options.MaxTerms.HasValue && termsProcessedThisRun >= options.MaxTerms.Value)
                {
                    break;
                }

                var workItem = bookmark.PendingTerms[0];
                var normTitle = MathTerm.NormalizeKey(workItem.PageTitle);

                if (bookmark.CompletedTerms.Contains(normTitle) || bookmark.SkippedNonMathPages.Contains(normTitle))
                {
                    bookmark.PendingTerms.RemoveAt(0);
                    continue;
                }

                bookmark.CurrentItem = normTitle;
                activeItems.Clear();
                activeItems.Add(normTitle);
                EmitProgress("Running");

                WikipediaPageContent? page;
                try
                {
                    await _rateLimiter.WaitForSlotAsync(cancellationToken).ConfigureAwait(false);
                    page = await _wikipedia.FetchPageAsync(normTitle, cancellationToken).ConfigureAwait(false);
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.Error(
                        ex,
                        "Failed fetching Wikipedia page for term. RunId={RunId}, PageTitle={PageTitle}, SourceArea={SourceArea}, Depth={Depth}, CompletedTerms={CompletedTerms}, PendingTerms={PendingTerms}",
                        bookmark.RunId,
                        normTitle,
                        workItem.SourceArea,
                        workItem.Depth,
                        bookmark.CompletedTerms.Count,
                        bookmark.PendingTerms.Count);
                    bookmark.PendingTerms.RemoveAt(0);
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (page is null)
                {
                    _logger.Warning(
                        "Wikipedia page not found for referenced term. RunId={RunId}, PageTitle={PageTitle}, SourceArea={SourceArea}, Depth={Depth}",
                        bookmark.RunId,
                        normTitle,
                        workItem.SourceArea,
                        workItem.Depth);
                    bookmark.SkippedNonMathPages.Add(normTitle);
                    bookmark.PendingTerms.RemoveAt(0);
                    bookmark.CurrentItem = null;
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var canonicalTitle = MathTerm.NormalizeKey(page.Title);
                if (bookmark.CompletedTerms.Contains(canonicalTitle))
                {
                    // Redirected to an already-scraped canonical term
                    bookmark.CompletedTerms.Add(normTitle);
                    bookmark.PendingTerms.RemoveAt(0);
                    bookmark.CurrentItem = null;
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (!_classifier.IsMathematicalPage(page))
                {
                    bookmark.SkippedNonMathPages.Add(normTitle);
                    bookmark.SkippedNonMathPages.Add(canonicalTitle);
                    bookmark.PendingTerms.RemoveAt(0);
                    bookmark.CurrentItem = null;
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var areas = workItem.SourceArea is not null
                    ? new[] { workItem.SourceArea }
                    : Array.Empty<string>();

                var term = _termExtractor.Extract(page, areas);
                if (string.IsNullOrWhiteSpace(term.TextDefinition))
                {
                    _logger.Warning(
                        "Extracted mathematical term has empty text definition. RunId={RunId}, PageTitle={PageTitle}, Url={Url}, SectionCount={SectionCount}",
                        bookmark.RunId,
                        term.PageTitle,
                        term.WikipediaUrl,
                        page.Sections.Count);
                }

                await _store.UpsertTermAsync(term, cancellationToken).ConfigureAwait(false);

                bookmark.CompletedTerms.Add(canonicalTitle);
                if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                {
                    bookmark.CompletedTerms.Add(normTitle);
                }

                bookmark.LastSavedTitle = term.PageTitle;
                bookmark.PendingTerms.RemoveAt(0);
                termsProcessedThisRun++;

                if (workItem.Depth < options.MaxDepth)
                {
                    foreach (var referenced in term.ReferencedTermTitles)
                    {
                        EnqueueTermIfNew(bookmark, new TermWorkItem(referenced, workItem.SourceArea, workItem.Depth + 1));
                    }
                }

                bookmark.CurrentItem = null;
                bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                EmitProgress("Running");
            }
        }
        catch (OperationCanceledException)
        {
            wasCancelled = true;
            bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
            // Persist bookmark using CancellationToken.None so interrupted state is never lost
            try
            {
                await _store.SaveBookmarkAsync(bookmark, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.Error(
                    ex,
                    "Failed saving bookmark during cancellation shutdown. RunId={RunId}, CompletedAreas={CompletedAreas}, CompletedTerms={CompletedTerms}, PendingTerms={PendingTerms}",
                    bookmark.RunId,
                    bookmark.CompletedAreas.Count,
                    bookmark.CompletedTerms.Count,
                    bookmark.PendingTerms.Count);
            }
        }

        sw.Stop();
        var finalSnapshot = new ScrapeProgressSnapshot(
            Status: wasCancelled ? "Cancelled" : "Completed",
            AreasCovered: bookmark.CompletedAreas.Count,
            QueuedAreas: bookmark.PendingSeeds.Count,
            TermsCovered: bookmark.CompletedTerms.Count,
            QueuedTerms: bookmark.PendingTerms.Count,
            CurrentlyScrapingTerms: [.. activeItems],
            LastSavedTitle: bookmark.LastSavedTitle,
            Elapsed: sw.Elapsed);

        var summary = new DictionaryBuildSummary(
            AreasCovered: bookmark.CompletedAreas.Count,
            TermsCovered: bookmark.CompletedTerms.Count,
            PendingTermsRemaining: bookmark.PendingTerms.Count,
            SkippedNonMathCount: bookmark.SkippedNonMathPages.Count,
            WasResumed: wasResumed,
            WasCancelled: wasCancelled,
            Elapsed: sw.Elapsed);

        if (wasCancelled)
        {
            _progressObserver.OnCancelled(summary, finalSnapshot);
            _lifecycleLogger.Information(
                "WikiMaths stopped due to cancellation; bookmark saved for resumption. RunId={RunId}, AreasCovered={AreasCovered}, TermsCovered={TermsCovered}, PendingTerms={PendingTerms}, ElapsedMs={ElapsedMs}",
                bookmark.RunId,
                summary.AreasCovered,
                summary.TermsCovered,
                summary.PendingTermsRemaining,
                (long)summary.Elapsed.TotalMilliseconds);
        }
        else
        {
            _progressObserver.OnCompleted(summary, finalSnapshot);
            _lifecycleLogger.Information(
                "WikiMaths stopped after completing run. RunId={RunId}, AreasCovered={AreasCovered}, TermsCovered={TermsCovered}, PendingTerms={PendingTerms}, ElapsedMs={ElapsedMs}",
                bookmark.RunId,
                summary.AreasCovered,
                summary.TermsCovered,
                summary.PendingTermsRemaining,
                (long)summary.Elapsed.TotalMilliseconds);
        }

        return summary;
    }

    private static CrawlBookmark CreateInitialBookmark(IReadOnlyList<SeedPageFragment> seeds)
    {
        var effectiveSeeds = seeds.Count > 0
            ? seeds.ToList()
            : [SeedPageFragment.DefaultAreasOfMathematics];

        return new CrawlBookmark
        {
            RunId = Guid.NewGuid().ToString("N"),
            IsInitialized = true,
            PendingSeeds = effectiveSeeds,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
    }

    private static void EnqueueTermIfNew(CrawlBookmark bookmark, TermWorkItem item)
    {
        var norm = MathTerm.NormalizeKey(item.PageTitle);
        if (bookmark.CompletedTerms.Contains(norm) || bookmark.SkippedNonMathPages.Contains(norm))
        {
            return;
        }

        foreach (var existing in bookmark.PendingTerms)
        {
            if (MathTerm.NormalizeKey(existing.PageTitle).Equals(norm, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        bookmark.PendingTerms.Add(item with { PageTitle = norm });
    }
}
