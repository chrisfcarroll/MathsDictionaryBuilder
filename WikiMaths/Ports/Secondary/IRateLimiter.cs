namespace WikiMaths.Ports.Secondary;

public interface IRateLimiter
{
    Task WaitForSlotAsync(CancellationToken cancellationToken = default);

    void NotifyRetryAfter(TimeSpan delay);
}
