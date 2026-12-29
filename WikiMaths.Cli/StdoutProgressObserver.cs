using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Cli;

public sealed class StdoutProgressObserver : IProgressObserver
{
    private readonly TextWriter _writer;

    public StdoutProgressObserver(TextWriter? writer = null)
    {
        _writer = writer ?? Console.Out;
    }

    public void OnProgress(ScrapeProgressSnapshot snapshot)
    {
        var active = snapshot.CurrentlyScrapingTerms.Count > 0
            ? string.Join(", ", snapshot.CurrentlyScrapingTerms)
            : "-";
        _writer.WriteLine(
            $"[{snapshot.Status}] areas={snapshot.AreasCovered} terms={snapshot.TermsCovered} queued_terms={snapshot.QueuedTerms} scraping=\"{active}\" last=\"{snapshot.LastSavedTitle ?? "-"}\"");
        _writer.Flush();
    }

    public void OnCompleted(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot)
    {
        _writer.WriteLine(
            $"[Completed] areas={summary.AreasCovered} terms={summary.TermsCovered} remaining={summary.PendingTermsRemaining} skipped_non_maths={summary.SkippedNonMathsCount} elapsed={summary.Elapsed:hh\\:mm\\:ss}");
        _writer.Flush();
    }

    public void OnCancelled(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot)
    {
        _writer.WriteLine(
            $"[Cancelled] areas={summary.AreasCovered} terms={summary.TermsCovered} remaining={summary.PendingTermsRemaining} bookmark_saved=true");
        _writer.WriteLine();
        _writer.Flush();
    }
}
