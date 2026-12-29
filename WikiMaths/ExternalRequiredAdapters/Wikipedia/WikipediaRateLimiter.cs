using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Wikipedia;

/// <summary>
/// Serializes Wikipedia API requests to respect MediaWiki etiquette for registered low-use accounts
/// (https://www.mediawiki.org/wiki/API:Etiquette) and honors server Retry-After backoff.
/// </summary>
public sealed class WikipediaRateLimiter : IRateLimiter, IDisposable
{
    private readonly TimeSpan _minInterval;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTimeOffset _nextAllowedUtc = DateTimeOffset.MinValue;

    public WikipediaRateLimiter(TimeSpan? minInterval = null, TimeProvider? timeProvider = null)
    {
        _minInterval = minInterval ?? TimeSpan.FromSeconds(1);
        if (_minInterval < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(minInterval), "Rate limit interval cannot be negative.");
        }

        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public TimeSpan MinInterval => _minInterval;

    public async Task WaitForSlotAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var now = _timeProvider.GetUtcNow();
            if (now < _nextAllowedUtc)
            {
                var delay = _nextAllowedUtc - now;
                if (delay > TimeSpan.Zero)
                {
                    await Task.Delay(delay, _timeProvider, cancellationToken).ConfigureAwait(false);
                }

                now = _timeProvider.GetUtcNow();
            }

            _nextAllowedUtc = now + _minInterval;
        }
        finally
        {
            _gate.Release();
        }
    }

    public void NotifyRetryAfter(TimeSpan delay)
    {
        if (delay <= TimeSpan.Zero)
        {
            return;
        }

        _gate.Wait();
        try
        {
            var target = _timeProvider.GetUtcNow() + delay;
            if (target > _nextAllowedUtc)
            {
                _nextAllowedUtc = target;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        _gate.Dispose();
    }
}
