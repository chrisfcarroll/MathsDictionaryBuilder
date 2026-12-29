using WikiMaths.Models;

namespace WikiMaths.Ports.Secondary;

public interface IPageClassifier
{
    Task<PageClassification> ClassifyAsync(
        WikipediaPageContent page,
        CancellationToken cancellationToken = default);
}
