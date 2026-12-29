using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

public static class PageClassifierFactory
{
    public static IPageClassifier Create(
        ClassifierConfig config,
        MathsTermClassifier baseClassifier,
        string baseDirectory,
        ILogger logger)
    {
        var heuristic = new HeuristicPageClassifierAdapter(baseClassifier);
        var provider = (config.Provider ?? "Heuristic").Trim();

        IPageClassifier? primary = provider.ToLowerInvariant() switch
        {
            "heuristic" => null,
            "onnxgliclass" or "onnx" or "gliclass" => new OnnxGliClassPageClassifierAdapter(config, baseDirectory, logger),
            "localllm" or "llm" or "ollama" => new LocalLlmHttpPageClassifierAdapter(config),
            _ => throw new ArgumentException(
                $"Unknown classifier provider '{config.Provider}'. Supported values: Heuristic, OnnxGliClass, LocalLlm.")
        };

        if (primary is null)
        {
            return heuristic;
        }

        return config.FallbackToHeuristicOnFailure
            ? new FallbackPageClassifierAdapter(primary, heuristic, config.MinConfidenceThreshold, logger)
            : primary;
    }
}
