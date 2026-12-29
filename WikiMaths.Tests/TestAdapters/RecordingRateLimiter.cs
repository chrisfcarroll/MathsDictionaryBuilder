using WikiMaths.Ports.Secondary;

namespace WikiMaths.Tests.TestAdapters;

public sealed class RecordingRateLimiter : IRateLimiter
{
    private readonly Action<int>? _onSlotAcquired;
    private readonly List<TimeSpan> _retryAfterDelays = [];
    private int _waitCount;

    public RecordingRateLimiter(Action<int>? onSlotAcquired = null)
    {
        _onSlotAcquired = onSlotAcquired;
    }

    public int WaitCount => _waitCount;
    public IReadOnlyList<TimeSpan> RetryAfterDelays => _retryAfterDelays;

    public Task WaitForSlotAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var count = Interlocked.Increment(ref _waitCount);
        _onSlotAcquired?.Invoke(count);
        return Task.CompletedTask;
    }

    public void NotifyRetryAfter(TimeSpan delay)
    {
        lock (_retryAfterDelays)
        {
            _retryAfterDelays.Add(delay);
        }
    }
}
