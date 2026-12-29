using System.Diagnostics;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using Xunit;

namespace WikiMaths.Tests;

public sealed class WikipediaRateLimiterTests
{
    [Fact]
    public async Task WaitForSlotAsync_EnforcesMinimumSpacingBetweenCalls()
    {
        using var limiter = new WikipediaRateLimiter(TimeSpan.FromMilliseconds(80));

        var sw = Stopwatch.StartNew();
        await limiter.WaitForSlotAsync(); // Immediate
        var firstMs = sw.ElapsedMilliseconds;

        await limiter.WaitForSlotAsync(); // Must wait ~80ms
        var secondMs = sw.ElapsedMilliseconds;

        Assert.True(firstMs < 60, $"First slot should be immediate, took {firstMs}ms");
        Assert.True(secondMs >= 65, $"Second slot should respect rate limit interval, took {secondMs}ms");
    }

    [Fact]
    public async Task NotifyRetryAfter_DelaysSubsequentSlot()
    {
        using var limiter = new WikipediaRateLimiter(TimeSpan.FromMilliseconds(10));

        await limiter.WaitForSlotAsync();
        limiter.NotifyRetryAfter(TimeSpan.FromMilliseconds(90));

        var sw = Stopwatch.StartNew();
        await limiter.WaitForSlotAsync();
        sw.Stop();

        Assert.True(sw.ElapsedMilliseconds >= 70, $"Expected Retry-After delay >= 70ms, got {sw.ElapsedMilliseconds}ms");
    }

    [Fact]
    public async Task WaitForSlotAsync_RespectsCancellationToken()
    {
        using var limiter = new WikipediaRateLimiter(TimeSpan.FromSeconds(10));
        await limiter.WaitForSlotAsync();

        using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => limiter.WaitForSlotAsync(cts.Token));
    }
}
