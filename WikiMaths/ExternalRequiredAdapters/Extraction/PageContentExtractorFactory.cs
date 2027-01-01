using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Extraction;

public static class PageContentExtractorFactory
{
    public static IPageContentExtractor Create(ExtractorConfig config, ILogger logger)
    {
        var provider = (config.Provider ?? "Deterministic").Trim();

        IPageContentExtractor? primary = provider.ToLowerInvariant() switch
        {
            "deterministic" or "heuristic" or "regex" => null,
            "localllm" or "llm" or "ollama" => new LocalLlmBlockSelectorExtractorAdapter(config),
            _ => throw new ArgumentException(
                $"Unknown extractor provider '{config.Provider}'. Supported values: Deterministic, LocalLlm.")
        };

        if (primary is null)
        {
            return new DeterministicPageContentExtractorAdapter();
        }

        return config.FallbackToDeterministicOnFailure
            ? new FallbackPageContentExtractorAdapter(primary, logger)
            : primary;
    }
}
