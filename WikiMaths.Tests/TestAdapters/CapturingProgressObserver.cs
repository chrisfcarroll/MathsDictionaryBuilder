using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Tests.TestAdapters;

public sealed class CapturingProgressObserver : IProgressObserver
{
    private readonly List<ScrapeProgressSnapshot> _snapshots = [];

    public IReadOnlyList<ScrapeProgressSnapshot> Snapshots => _snapshots;
    public DictionaryBuildSummary? CompletedSummary { get; private set; }
    public DictionaryBuildSummary? CancelledSummary { get; private set; }
    public ScrapeProgressSnapshot? FinalSnapshot { get; private set; }

    public void OnProgress(ScrapeProgressSnapshot snapshot)
    {
        _snapshots.Add(snapshot);
    }

    public void OnCompleted(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot)
    {
        CompletedSummary = summary;
        FinalSnapshot = finalSnapshot;
    }

    public void OnCancelled(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot)
    {
        CancelledSummary = summary;
        FinalSnapshot = finalSnapshot;
    }
}
