using WikiMaths.Models;

namespace WikiMaths.Ports.Secondary;

public interface IWikipediaGateway
{
    Task AuthenticateAsync(WikipediaCredentials credentials, CancellationToken cancellationToken = default);

    Task<WikipediaPageContent?> FetchPageAsync(string pageTitle, CancellationToken cancellationToken = default);
}
