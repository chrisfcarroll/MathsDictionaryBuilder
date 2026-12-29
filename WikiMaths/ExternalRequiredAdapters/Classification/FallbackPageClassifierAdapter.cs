using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

/// <summary>
/// Wraps a primary NN/LLM classifier and falls back to a deterministic classifier on runtime failure
/// or sub-threshold confidence, logging full context.
/// </summary>
public sealed class FallbackPageClassifierAdapter : IPageClassifier, IDisposable
{
    private readonly IPageClassifier _primary;
    private readonly IPageClassifier _fallback;
    private readonly double _minConfidence;
    private readonly ILogger _logger;
    private bool _primaryUnavailableLogged;

    public FallbackPageClassifierAdapter(
        IPageClassifier primary,
        IPageClassifier fallback,
        double minConfidence,
        ILogger logger)
    {
        _primary = primary;
        _fallback = fallback;
        _minConfidence = minConfidence;
        _logger = logger;
    }

    public async Task<PageClassification> ClassifyAsync(
        WikipediaPageContent page,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await _primary.ClassifyAsync(page, cancellationToken).ConfigureAwait(false);
            if (result.Confidence >= _minConfidence)
            {
                return result;
            }

            _logger.Warning(
                "Primary classifier confidence below threshold; falling back. PageTitle={PageTitle}, PrimaryClassifier={PrimaryClassifier}, PredictedKind={PredictedKind}, Confidence={Confidence}, Threshold={Threshold}",
                page.Title,
                result.ClassifierName,
                result.Kind,
                result.Confidence,
                _minConfidence);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            if (!_primaryUnavailableLogged)
            {
                _primaryUnavailableLogged = true;
                _logger.Warning(
                    ex,
                    "Primary classifier failed; falling back to heuristic classifier. PageTitle={PageTitle}, PrimaryType={PrimaryType}",
                    page.Title,
                    _primary.GetType().Name);
            }
        }

        return await _fallback.ClassifyAsync(page, cancellationToken).ConfigureAwait(false);
    }

    public void Dispose()
    {
        if (_primary is IDisposable d1) d1.Dispose();
        if (_fallback is IDisposable d2) d2.Dispose();
    }
}
