using WikiMaths.Models;

namespace WikiMaths.Ports.Secondary;

public interface IProgressObserver
{
    void OnProgress(ScrapeProgressSnapshot snapshot);

    void OnCompleted(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot);

    void OnCancelled(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot);
}
