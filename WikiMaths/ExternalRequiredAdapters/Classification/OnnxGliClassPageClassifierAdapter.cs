using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Serilog;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.ExternalRequiredAdapters.Classification;

/// <summary>
/// Runs a GLiClass UniEncoder ONNX zero-shot classifier (e.g. <c>knowledgator/gliclass-modern-base-v2.0-init</c>)
/// directly in-process via <see cref="InferenceSession"/>.
/// </summary>
public sealed class OnnxGliClassPageClassifierAdapter : IPageClassifier, IDisposable
{
    private readonly ClassifierConfig _config;
    private readonly string _baseDirectory;
    private readonly ILogger _logger;
    private readonly SemaphoreSlim _initLock = new(1, 1);

    private InferenceSession? _session;
    private HuggingFaceBpeTokenizer? _tokenizer;
    private bool _disposed;

    public OnnxGliClassPageClassifierAdapter(
        ClassifierConfig config,
        string baseDirectory,
        ILogger logger)
    {
        _config = config;
        _baseDirectory = baseDirectory;
        _logger = logger;
    }

    public static string FormatUniEncoderPrompt(
        string text,
        IReadOnlyList<string> labels,
        bool promptFirst)
    {
        var labelPrompt = string.Concat(labels.Select(l => $"<<LABEL>>{l}")) + "<<SEP>>";
        return promptFirst ? labelPrompt + text : text + labelPrompt;
    }

    public static double[] Sigmoid(ReadOnlySpan<float> logits)
    {
        var probs = new double[logits.Length];
        for (var i = 0; i < logits.Length; i++)
        {
            probs[i] = 1.0 / (1.0 + Math.Exp(-logits[i]));
        }

        return probs;
    }

    public async Task<PageClassification> ClassifyAsync(
        WikipediaPageContent page,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(page);
        await EnsureInitializedAsync(cancellationToken).ConfigureAwait(false);

        var labels = PageFeatureBuilder.TaxonomyLabels;
        var labelStrings = labels.Select(l => l.ZeroShotLabel).ToList();
        var pageText = PageFeatureBuilder.BuildClassificationText(page);
        var formatted = FormatUniEncoderPrompt(pageText, labelStrings, _config.OnnxPromptFirst);

        var inputIds = _tokenizer!.Encode(formatted, _config.MaxInputTokens, addSpecialTokens: true);
        var attentionMask = new long[inputIds.Length];
        Array.Fill(attentionMask, 1L);

        var inputIdsTensor = new DenseTensor<long>(inputIds, [1, inputIds.Length]);
        var attentionMaskTensor = new DenseTensor<long>(attentionMask, [1, attentionMask.Length]);

        var inputs = new List<NamedOnnxValue>(2)
        {
            NamedOnnxValue.CreateFromTensor("input_ids", inputIdsTensor),
            NamedOnnxValue.CreateFromTensor("attention_mask", attentionMaskTensor)
        };

        using var results = _session!.Run(inputs);
        var outputTensor = results.First().AsTensor<float>();
        var rawLogits = outputTensor.ToArray();
        var scoreCount = Math.Min(rawLogits.Length, labels.Count);
        var probs = Sigmoid(rawLogits.AsSpan(0, scoreCount));

        var bestIdx = 0;
        var bestScore = probs.Length > 0 ? probs[0] : 0.0;
        for (var i = 1; i < probs.Length; i++)
        {
            if (probs[i] > bestScore)
            {
                bestScore = probs[i];
                bestIdx = i;
            }
        }

        var chosen = labels[bestIdx];
        return new PageClassification(
            chosen.Kind,
            bestScore,
            $"OnnxGliClass({_config.HuggingFaceRepo})",
            $"Top zero-shot label '{chosen.ZeroShotLabel}' ({bestScore:P1})");
    }

    private async Task EnsureInitializedAsync(CancellationToken cancellationToken)
    {
        if (_session is not null && _tokenizer is not null)
        {
            return;
        }

        await _initLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_session is not null && _tokenizer is not null)
            {
                return;
            }

            var modelPath = ResolvePath(_config.OnnxModelPath);
            var tokenizerPath = ResolvePath(_config.OnnxTokenizerPath);

            if ((!File.Exists(modelPath) || !File.Exists(tokenizerPath)) && _config.AutoDownloadOnnxModel)
            {
                await DownloadFromHuggingFaceAsync(modelPath, tokenizerPath, cancellationToken).ConfigureAwait(false);
            }

            if (!File.Exists(modelPath))
            {
                throw new FileNotFoundException(
                    $"ONNX GLiClass model not found at '{modelPath}'. Enable Classifier.AutoDownloadOnnxModel or download '{_config.HuggingFaceRepo}/{_config.HuggingFaceModelFile}'.",
                    modelPath);
            }

            if (!File.Exists(tokenizerPath))
            {
                throw new FileNotFoundException(
                    $"ONNX tokenizer not found at '{tokenizerPath}'. Download '{_config.HuggingFaceRepo}/tokenizer.json'.",
                    tokenizerPath);
            }

            _tokenizer = HuggingFaceBpeTokenizer.LoadFromFile(tokenizerPath);
            var sessionOptions = new SessionOptions
            {
                GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_ALL
            };
            _session = new InferenceSession(modelPath, sessionOptions);
        }
        finally
        {
            _initLock.Release();
        }
    }

    private async Task DownloadFromHuggingFaceAsync(
        string modelPath,
        string tokenizerPath,
        CancellationToken cancellationToken)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "WikiMaths/1.0");

        if (!File.Exists(tokenizerPath))
        {
            var tokUrl = $"https://huggingface.co/{_config.HuggingFaceRepo}/resolve/main/tokenizer.json";
            await DownloadFileAsync(client, tokUrl, tokenizerPath, cancellationToken).ConfigureAwait(false);
        }

        if (!File.Exists(modelPath))
        {
            var modelUrl = $"https://huggingface.co/{_config.HuggingFaceRepo}/resolve/main/{_config.HuggingFaceModelFile}";
            await DownloadFileAsync(client, modelUrl, modelPath, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task DownloadFileAsync(
        HttpClient client,
        string url,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        var dir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        _logger.Warning("Downloading ONNX classification asset. Url={Url}, DestinationPath={DestinationPath}", url, destinationPath);
        using var resp = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();

        var tempPath = destinationPath + ".tmp";
        await using (var fs = File.Create(tempPath))
        {
            await resp.Content.CopyToAsync(fs, cancellationToken).ConfigureAwait(false);
        }

        File.Move(tempPath, destinationPath, overwrite: true);
    }

    private string ResolvePath(string configured) =>
        Path.IsPathRooted(configured) ? configured : Path.GetFullPath(Path.Combine(_baseDirectory, configured));

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _session?.Dispose();
        _initLock.Dispose();
        _disposed = true;
    }
}
