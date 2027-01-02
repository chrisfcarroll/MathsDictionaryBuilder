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
    private readonly IMathsDictionaryStore _store;
    private readonly IRateLimiter _rateLimiter;
    private readonly IProgressObserver _progressObserver;
    private readonly IPageClassifier _pageClassifier;
    private readonly MathsAreaExtractor _areaExtractor;
    private readonly MathsTermExtractor _termExtractor;
    private readonly DomainEntityExtractor _entityExtractor;
    private readonly IPageContentExtractor? _contentExtractor;
    private readonly IWikidataOntologyGateway? _wikidataGateway;
    private readonly ILogger _logger;
    private readonly ILogger _lifecycleLogger;

    public DictionaryBuilderRole(
        IWikipediaGateway wikipedia,
        IMathsDictionaryStore store,
        IRateLimiter rateLimiter,
        IProgressObserver progressObserver,
        IPageClassifier pageClassifier,
        MathsAreaExtractor areaExtractor,
        MathsTermExtractor termExtractor,
        DomainEntityExtractor entityExtractor,
        ILogger logger,
        IPageContentExtractor? contentExtractor = null,
        IWikidataOntologyGateway? wikidataGateway = null)
    {
        _wikipedia = wikipedia;
        _store = store;
        _rateLimiter = rateLimiter;
        _progressObserver = progressObserver;
        _pageClassifier = pageClassifier;
        _areaExtractor = areaExtractor;
        _termExtractor = termExtractor;
        _entityExtractor = entityExtractor;
        _contentExtractor = contentExtractor;
        _wikidataGateway = wikidataGateway;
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
                Elapsed: sw.Elapsed,
                PeopleCovered: bookmark.CompletedPeople.Count,
                PublicationsCovered: bookmark.CompletedPublications.Count,
                OtherTopicsCovered: bookmark.CompletedOtherTopics.Count,
                IrrelevanciesSkipped: bookmark.SkippedNonMathsPages.Count));
        }

        EmitProgress(wasResumed ? "Resuming" : "Starting");

        try
        {
            while (bookmark.PendingSeeds.Count > 0)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var seed = bookmark.PendingSeeds[0];
                if (seed.Kind == SeedKind.Term)
                {
                    EnqueueTermIfNew(bookmark, new TermWorkItem(seed.PageTitle, null, 0));
                    bookmark.PendingSeeds.RemoveAt(0);
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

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
                var normTitle = MathsTerm.NormalizeKey(workItem.PageTitle);

                if (bookmark.IsAlreadyProcessed(normTitle) ||
                    await _store.IsIrrelevantAsync(normTitle, cancellationToken).ConfigureAwait(false))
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
                    await RecordIrrelevancyAsync(
                        bookmark,
                        normTitle,
                        MathsTerm.BuildWikipediaUrl(normTitle),
                        "Page not found on Wikipedia",
                        1.0,
                        cancellationToken).ConfigureAwait(false);
                    bookmark.PendingTerms.RemoveAt(0);
                    bookmark.CurrentItem = null;
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                var canonicalTitle = MathsTerm.NormalizeKey(page.Title);
                if (bookmark.IsAlreadyProcessed(canonicalTitle) ||
                    await _store.IsIrrelevantAsync(canonicalTitle, cancellationToken).ConfigureAwait(false))
                {
                    bookmark.SkippedNonMathsPages.Add(normTitle);
                    bookmark.PendingTerms.RemoveAt(0);
                    bookmark.CurrentItem = null;
                    bookmark.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    await _store.SaveBookmarkAsync(bookmark, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (_wikidataGateway is not null &&
                    !string.IsNullOrWhiteSpace(page.WikidataQid) &&
                    page.WikidataOntology is null)
                {
                    var wdMap = await _wikidataGateway
                        .FetchByQidsAsync([page.WikidataQid], cancellationToken)
                        .ConfigureAwait(false);
                    if (wdMap.TryGetValue(page.WikidataQid, out var ont))
                    {
                        page = page with { WikidataOntology = ont };
                    }
                }

                var classification = await _pageClassifier.ClassifyAsync(page, cancellationToken).ConfigureAwait(false);

                switch (classification.Kind)
                {
                    case PageKind.InformalMathsObject:
                    case PageKind.DefinedMathsObject:
                    case PageKind.AxiomatisedStructure:
                    case PageKind.MathsOperation:
                    case PageKind.MathsProperty:
                    case PageKind.MathsRelationship:
                    case PageKind.MathsTheorem:
                    {
                        var areas = workItem.SourceArea is not null
                            ? new[] { workItem.SourceArea }
                            : Array.Empty<string>();

                        var termKind = classification.ToTermKind();
                        MathsTerm term;
                        if (_contentExtractor is not null)
                        {
                            var docBlocks = WikipediaHtmlParser.ParseDocumentBlocks(page);
                            var selection = await _contentExtractor
                                .SelectTermBlocksAsync(page, termKind, docBlocks, cancellationToken)
                                .ConfigureAwait(false);
                            term = selection is { HasAnySelection: true }
                                ? _termExtractor.ExtractFromSelection(
                                    page,
                                    docBlocks,
                                    selection,
                                    areas,
                                    kind: termKind,
                                    classificationConfidence: classification.Confidence,
                                    classificationSource: classification.ClassifierName)
                                : _termExtractor.Extract(
                                    page,
                                    areas,
                                    kind: termKind,
                                    classificationConfidence: classification.Confidence,
                                    classificationSource: classification.ClassifierName);
                        }
                        else
                        {
                            term = _termExtractor.Extract(
                                page,
                                areas,
                                kind: termKind,
                                classificationConfidence: classification.Confidence,
                                classificationSource: classification.ClassifierName);
                        }

                        ValidateExtractedTerm(bookmark, term, page.Sections.Count);

                        await _store.UpsertTermAsync(term, cancellationToken).ConfigureAwait(false);
                        bookmark.CompletedTerms.Add(canonicalTitle);
                        if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            bookmark.CompletedAliases.Add(normTitle);
                        }

                        bookmark.LastSavedTitle = $"{term.PageTitle} ({term.Kind})";
                        termsProcessedThisRun++;

                        if (workItem.Depth < options.MaxDepth)
                        {
                            foreach (var referenced in term.ReferencedTermTitles)
                            {
                                EnqueueTermIfNew(bookmark, new TermWorkItem(referenced, workItem.SourceArea, workItem.Depth + 1));
                            }
                        }

                        break;
                    }

                    case PageKind.Area:
                    {
                        var extractedAreas = _areaExtractor.ExtractAreasFromSection(page, null);
                        foreach (var area in extractedAreas)
                        {
                            var mergedArea = await MergeWithExistingAreaAsync(area, cancellationToken).ConfigureAwait(false);
                            await _store.UpsertAreaAsync(mergedArea, cancellationToken).ConfigureAwait(false);
                            bookmark.CompletedAreas.Add(mergedArea.Key);
                            bookmark.LastSavedTitle = $"{mergedArea.Name} (Area)";

                            if (workItem.Depth < options.MaxDepth)
                            {
                                foreach (var baseTerm in area.BaseTerms)
                                {
                                    EnqueueTermIfNew(bookmark, new TermWorkItem(baseTerm, mergedArea.Name, workItem.Depth + 1));
                                }
                            }
                        }

                        bookmark.CompletedAreaPages.Add(canonicalTitle);
                        if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            bookmark.CompletedAliases.Add(normTitle);
                        }

                        break;
                    }

                    case PageKind.Person:
                    {
                        var person = _entityExtractor.ExtractPerson(page);
                        var filteredRelated = new List<string>(person.RelatedDomainTitles.Count);
                        foreach (var relatedTitle in person.RelatedDomainTitles)
                        {
                            if (!bookmark.SkippedNonMathsPages.Contains(relatedTitle) &&
                                !await _store.IsIrrelevantAsync(relatedTitle, cancellationToken).ConfigureAwait(false))
                            {
                                filteredRelated.Add(relatedTitle);
                            }
                        }

                        if (_wikidataGateway is not null && filteredRelated.Count > 0)
                        {
                            var relatedOntologies = await _wikidataGateway
                                .FetchByWikipediaTitlesAsync(filteredRelated, cancellationToken)
                                .ConfigureAwait(false);
                            if (relatedOntologies.Count > 0)
                            {
                                filteredRelated = filteredRelated
                                    .Where(t => !relatedOntologies.TryGetValue(t, out var ont) || !ont.IsNonDomainPersonRelationTarget)
                                    .ToList();
                            }
                        }

                        if (_contentExtractor is not null && filteredRelated.Count > 0)
                        {
                            var semanticRelated = await _contentExtractor
                                .FilterPersonDomainLinksAsync(page, filteredRelated, cancellationToken)
                                .ConfigureAwait(false);
                            if (semanticRelated is not null)
                            {
                                filteredRelated = [.. semanticRelated];
                            }
                        }

                        person = person with { RelatedDomainTitles = filteredRelated };
                        await _store.UpsertPersonAsync(person, cancellationToken).ConfigureAwait(false);
                        bookmark.CompletedPeople.Add(canonicalTitle);
                        if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            bookmark.CompletedAliases.Add(normTitle);
                        }

                        bookmark.LastSavedTitle = $"{person.Name} (Person)";

                        if (options.RecurseIntoPeople && workItem.Depth < options.MaxDepth)
                        {
                            foreach (var related in person.RelatedDomainTitles)
                            {
                                EnqueueTermIfNew(bookmark, new TermWorkItem(related, workItem.SourceArea, workItem.Depth + 1));
                            }
                        }

                        break;
                    }

                    case PageKind.Publication:
                    {
                        var publication = _entityExtractor.ExtractPublication(page);
                        await _store.UpsertPublicationAsync(publication, cancellationToken).ConfigureAwait(false);
                        bookmark.CompletedPublications.Add(canonicalTitle);
                        if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            bookmark.CompletedAliases.Add(normTitle);
                        }

                        bookmark.LastSavedTitle = $"{publication.Title} (Publication)";

                        if (options.RecurseIntoPublications && workItem.Depth < options.MaxDepth)
                        {
                            foreach (var related in publication.RelatedDomainTitles)
                            {
                                EnqueueTermIfNew(bookmark, new TermWorkItem(related, workItem.SourceArea, workItem.Depth + 1));
                            }
                        }

                        break;
                    }

                    case PageKind.OtherTopic:
                    {
                        var topic = _entityExtractor.ExtractOtherTopic(page);
                        await _store.UpsertOtherTopicAsync(topic, cancellationToken).ConfigureAwait(false);
                        bookmark.CompletedOtherTopics.Add(canonicalTitle);
                        if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            bookmark.CompletedAliases.Add(normTitle);
                        }

                        bookmark.LastSavedTitle = $"{topic.Title} (OtherTopic)";

                        if (options.RecurseIntoOtherTopics && workItem.Depth < options.MaxDepth)
                        {
                            foreach (var referenced in topic.ReferencedTitles)
                            {
                                EnqueueTermIfNew(bookmark, new TermWorkItem(referenced, workItem.SourceArea, workItem.Depth + 1));
                            }
                        }

                        break;
                    }

                    case PageKind.Irrelevancy:
                    default:
                    {
                        await RecordIrrelevancyAsync(
                            bookmark,
                            canonicalTitle,
                            page.CanonicalUrl,
                            classification.Reason ?? $"Classified as Irrelevancy by {classification.ClassifierName}",
                            classification.Confidence,
                            cancellationToken).ConfigureAwait(false);

                        if (!canonicalTitle.Equals(normTitle, StringComparison.OrdinalIgnoreCase))
                        {
                            await RecordIrrelevancyAsync(
                                bookmark,
                                normTitle,
                                MathsTerm.BuildWikipediaUrl(normTitle),
                                $"Alias of irrelevant page '{canonicalTitle}'",
                                classification.Confidence,
                                cancellationToken).ConfigureAwait(false);
                        }

                        break;
                    }
                }

                bookmark.PendingTerms.RemoveAt(0);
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
            Elapsed: sw.Elapsed,
            PeopleCovered: bookmark.CompletedPeople.Count,
            PublicationsCovered: bookmark.CompletedPublications.Count,
            OtherTopicsCovered: bookmark.CompletedOtherTopics.Count,
            IrrelevanciesSkipped: bookmark.SkippedNonMathsPages.Count);

        var summary = new DictionaryBuildSummary(
            AreasCovered: bookmark.CompletedAreas.Count,
            TermsCovered: bookmark.CompletedTerms.Count,
            PendingTermsRemaining: bookmark.PendingTerms.Count,
            SkippedNonMathsCount: bookmark.SkippedNonMathsPages.Count,
            WasResumed: wasResumed,
            WasCancelled: wasCancelled,
            Elapsed: sw.Elapsed,
            PeopleCovered: bookmark.CompletedPeople.Count,
            PublicationsCovered: bookmark.CompletedPublications.Count,
            OtherTopicsCovered: bookmark.CompletedOtherTopics.Count);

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

    private void ValidateExtractedTerm(CrawlBookmark bookmark, MathsTerm term, int sectionCount)
    {
        if (string.IsNullOrWhiteSpace(term.TextDefinition))
        {
            _logger.Warning(
                "Extracted mathematical term has no informal or formal definition. RunId={RunId}, PageTitle={PageTitle}, TermKind={TermKind}, Url={Url}, SectionCount={SectionCount}",
                bookmark.RunId,
                term.PageTitle,
                term.Kind,
                term.WikipediaUrl,
                sectionCount);
            return;
        }

        if (term.Kind == TermKind.DefinedObject && string.IsNullOrWhiteSpace(term.FormalDefinition))
        {
            _logger.Warning(
                "Defined maths object lacks a formal definition; stored informal definition only. RunId={RunId}, PageTitle={PageTitle}, Url={Url}",
                bookmark.RunId,
                term.PageTitle,
                term.WikipediaUrl);
        }
        else if (term.Kind == TermKind.AxiomatisedStructure && term.Axioms.Count == 0 && string.IsNullOrWhiteSpace(term.FormalDefinition))
        {
            _logger.Warning(
                "Axiomatised structure lacks extracted axioms and formal definition. RunId={RunId}, PageTitle={PageTitle}, Url={Url}",
                bookmark.RunId,
                term.PageTitle,
                term.WikipediaUrl);
        }
    }

    private async Task<MathsArea> MergeWithExistingAreaAsync(MathsArea incoming, CancellationToken cancellationToken)
    {
        var existing = await _store.GetAreaAsync(incoming.Key, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            return incoming;
        }

        var mergedTerms = existing.BaseTerms
            .Concat(incoming.BaseTerms)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        var bestDescription = incoming.TopLevelDescription.Length >= existing.TopLevelDescription.Length
            ? incoming.TopLevelDescription
            : existing.TopLevelDescription;

        return incoming with
        {
            TopLevelDescription = bestDescription,
            BaseTerms = mergedTerms
        };
    }

    private async Task RecordIrrelevancyAsync(
        CrawlBookmark bookmark,
        string pageTitle,
        string url,
        string reason,
        double confidence,
        CancellationToken cancellationToken)
    {
        var norm = MathsTerm.NormalizeKey(pageTitle);
        bookmark.SkippedNonMathsPages.Add(norm);
        await _store.UpsertIrrelevancyAsync(
            new IrrelevantPage(norm, url, reason, confidence, DateTimeOffset.UtcNow),
            cancellationToken).ConfigureAwait(false);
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
        var norm = MathsTerm.NormalizeKey(item.PageTitle);
        if (bookmark.IsAlreadyProcessed(norm))
        {
            return;
        }

        foreach (var existing in bookmark.PendingTerms)
        {
            if (MathsTerm.NormalizeKey(existing.PageTitle).Equals(norm, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        bookmark.PendingTerms.Add(item with { PageTitle = norm });
    }
}
