using System.Text;
using System.Text.Json;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

/// <summary>
/// Calls any local OpenAI-compatible LLM server (Ollama, llama.cpp llama-server, LM Studio, vLLM)
/// using AOT-safe source-generated JSON.
/// </summary>
public sealed class LocalLlmHttpPageClassifierAdapter : IPageClassifier, IDisposable
{
    private readonly ClassifierConfig _config;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;

    private static readonly string SystemPrompt = BuildSystemPrompt();

    public LocalLlmHttpPageClassifierAdapter(
        ClassifierConfig config,
        HttpClient? httpClient = null)
    {
        _config = config;
        if (httpClient is not null)
        {
            _httpClient = httpClient;
            _ownsHttpClient = false;
        }
        else
        {
            _httpClient = new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(Math.Max(5, config.LocalLlmTimeoutSeconds))
            };
            _ownsHttpClient = true;
        }
    }

    public async Task<PageClassification> ClassifyAsync(
        WikipediaPageContent page,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);

        var request = new ChatCompletionRequest
        {
            Model = _config.LocalLlmModel,
            Temperature = 0.0,
            Messages =
            [
                new ChatMessageDto { Role = "system", Content = SystemPrompt },
                new ChatMessageDto { Role = "user", Content = PageFeatureBuilder.BuildClassificationText(page) }
            ]
        };

        var payloadJson = JsonSerializer.Serialize(request, AdapterJsonContext.Default.ChatCompletionRequest);
        using var content = new StringContent(payloadJson, Encoding.UTF8, "application/json");
        using var resp = await _httpClient.PostAsync(_config.LocalLlmEndpoint, content, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        var responseJson = await resp.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        var completion = JsonSerializer.Deserialize(responseJson, AdapterJsonContext.Default.ChatCompletionResponse);
        var messageContent = completion?.Choices?.FirstOrDefault()?.Message?.Content;

        if (string.IsNullOrWhiteSpace(messageContent))
        {
            throw new InvalidOperationException($"Local LLM '{_config.LocalLlmModel}' returned an empty classification response.");
        }

        return ParseClassificationJson(messageContent, $"LocalLlm({_config.LocalLlmModel})");
    }

    public static PageClassification ParseClassificationJson(string rawOutput, string classifierName)
    {
        var cleaned = ExtractJsonObject(rawOutput);
        var parsed = JsonSerializer.Deserialize(cleaned, AdapterJsonContext.Default.LlmClassificationResult);

        if (parsed is null || !PageFeatureBuilder.TryParsePageKind(parsed.Kind, out var kind))
        {
            throw new InvalidOperationException($"Could not parse PageKind from local LLM response: '{rawOutput}'.");
        }

        var confidence = parsed.Confidence is > 0 and <= 1.0 ? parsed.Confidence : 0.85;
        return new PageClassification(kind, confidence, classifierName, parsed.Reason);
    }

    private static string ExtractJsonObject(string raw)
    {
        var trimmed = raw.Trim();
        var start = trimmed.IndexOf('{');
        var end = trimmed.LastIndexOf('}');
        if (start >= 0 && end > start)
        {
            return trimmed[start..(end + 1)];
        }

        return trimmed;
    }

    private static string BuildSystemPrompt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("You classify Wikipedia articles for a mathematical dictionary.");
        sb.AppendLine("Respond with ONLY a JSON object: {\"kind\":\"<Kind>\",\"confidence\":0.0-1.0,\"reason\":\"<brief>\"}.");
        sb.AppendLine("Valid values for kind:");
        foreach (var label in PageFeatureBuilder.TaxonomyLabels)
        {
            sb.Append("- ").Append(label.Kind).Append(": ").AppendLine(label.Description);
        }

        return sb.ToString();
    }

    public void Dispose()
    {
        if (_ownsHttpClient)
        {
            _httpClient.Dispose();
        }
    }
}
