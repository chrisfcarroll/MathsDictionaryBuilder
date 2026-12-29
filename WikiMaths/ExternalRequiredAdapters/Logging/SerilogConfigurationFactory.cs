using Serilog;
using Serilog.Core;
using Serilog.Events;
using WikiMaths.Models;
using WikiMaths.Roles;

namespace WikiMaths.ExternalRequiredAdapters.Logging;

/// <summary>
/// Uses rolling flat files (<c>Serilog.Sinks.File</c>) rather than <c>Serilog.Sinks.SQLite</c>:
/// audited v7.0.0 (https://github.com/saleem-mirza/serilog-sinks-sqlite/commit/c42694873f9328915b04b6b0f7bb9bd3800faaae)
/// had no malicious code in source, but its NuGet binary lacks reproducible-build provenance and
/// <c>LogEventExtensions.Json</c> uses reflection-based <c>JsonSerializer.Serialize</c>, which fails under NativeAOT.
/// </summary>
public static class SerilogConfigurationFactory
{
    public const string DefaultOutputTemplate =
        "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] [{SourceContext}] {Message:lj} {Properties:j}{NewLine}{Exception}";

    public static Logger CreateRollingFileLogger(LoggingConfig config, string baseDirectory)
    {
        ArgumentNullException.ThrowIfNull(config);

        var minLevel = ParseLogLevel(config.DefaultLevel);
        var logPath = string.IsNullOrWhiteSpace(config.LogFilePath)
            ? Path.Combine(baseDirectory, "logs", "wikimaths-.log")
            : Path.IsPathRooted(config.LogFilePath)
                ? config.LogFilePath
                : Path.Combine(baseDirectory, config.LogFilePath);

        var logDir = Path.GetDirectoryName(logPath);
        if (!string.IsNullOrWhiteSpace(logDir))
        {
            Directory.CreateDirectory(logDir);
        }

        return CreateBaseConfiguration(minLevel)
            .WriteTo.File(
                path: logPath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: Math.Max(1, config.RetainedFileCountLimit),
                outputTemplate: DefaultOutputTemplate,
                shared: true)
            .CreateLogger();
    }

    /// <summary>
    /// Defaults to <see cref="LogEventLevel.Warning"/> while allowing start, restart/resume, and stop
    /// events under <see cref="DictionaryBuilderRole.LifecycleSourceContext"/>.
    /// </summary>
    public static LoggerConfiguration CreateBaseConfiguration(LogEventLevel defaultLevel = LogEventLevel.Warning) =>
        new LoggerConfiguration()
            .MinimumLevel.Is(defaultLevel)
            .MinimumLevel.Override(DictionaryBuilderRole.LifecycleSourceContext, LogEventLevel.Information)
            .Enrich.FromLogContext();

    public static LogEventLevel ParseLogLevel(string? level) =>
        Enum.TryParse<LogEventLevel>(level, ignoreCase: true, out var parsed)
            ? parsed
            : LogEventLevel.Warning;
}
