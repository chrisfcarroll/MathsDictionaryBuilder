using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Tests.TestAdapters;

/// <summary>
/// Enforces a process-wide cap of 20 live Wikipedia API calls across all integration tests.
/// </summary>
public static class IntegrationCallBudget
{
    public const int MaxWikipediaCalls = 20;
    private static int _totalCalls;

    public static int TotalCalls => Volatile.Read(ref _totalCalls);

    public static int ReserveCall(string reason)
    {
        var next = Interlocked.Increment(ref _totalCalls);
        if (next > MaxWikipediaCalls)
        {
            throw new InvalidOperationException(
                $"Integration test Wikipedia API call budget exceeded ({next} > {MaxWikipediaCalls}) on '{reason}'.");
        }

        return next;
    }
}

public sealed class BudgetedWikipediaGateway : IWikipediaGateway
{
    private readonly IWikipediaGateway _inner;

    public BudgetedWikipediaGateway(IWikipediaGateway inner)
    {
        _inner = inner;
    }

    public Task AuthenticateAsync(WikipediaCredentials credentials, CancellationToken cancellationToken = default)
    {
        if (credentials.HasCredentials)
        {
            IntegrationCallBudget.ReserveCall("Authenticate.Token");
            IntegrationCallBudget.ReserveCall("Authenticate.Login");
        }

        return _inner.AuthenticateAsync(credentials, cancellationToken);
    }

    public Task<WikipediaPageContent?> FetchPageAsync(string pageTitle, CancellationToken cancellationToken = default)
    {
        IntegrationCallBudget.ReserveCall($"FetchPage:{pageTitle}");
        return _inner.FetchPageAsync(pageTitle, cancellationToken);
    }
}
