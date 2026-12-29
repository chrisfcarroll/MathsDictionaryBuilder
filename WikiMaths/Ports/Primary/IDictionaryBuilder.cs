using WikiMaths.Models;

namespace WikiMaths.Ports.Primary;

public interface IDictionaryBuilder
{
    Task<DictionaryBuildSummary> BuildAsync(
        DictionaryBuildOptions options,
        CancellationToken cancellationToken = default);
}
