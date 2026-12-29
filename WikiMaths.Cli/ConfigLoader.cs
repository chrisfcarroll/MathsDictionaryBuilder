using System.Text.Json;
using WikiMaths.Models;
using WikiMaths.ExternalRequiredAdapters.Wikipedia;

namespace WikiMaths.Cli;

public sealed class PlaintextPasswordInConfigException : InvalidOperationException
{
    public PlaintextPasswordInConfigException(string propertyPath)
        : base($"Configuration file contains a forbidden plaintext credential property '{propertyPath}'. Passwords must be provided via CLI input or environment variable, never stored in config.")
    {
        PropertyPath = propertyPath;
    }

    public string PropertyPath { get; }
}

/// <summary>
/// Loads JSON configuration and rejects any non-empty plaintext credential field.
/// </summary>
public static class ConfigLoader
{
    private static readonly HashSet<string> ForbiddenCredentialKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "password",
        "botpassword",
        "passwd",
        "pwd",
        "secret",
        "clientsecret",
        "oauthsecret",
        "lgpassword"
    };

    public static WikiMathsConfig LoadFromFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        var json = File.ReadAllText(path);
        return LoadFromJson(json);
    }

    public static WikiMathsConfig LoadFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);

        using (var doc = JsonDocument.Parse(json))
        {
            ValidateNoPlaintextPasswords(doc.RootElement, string.Empty);
        }

        return JsonSerializer.Deserialize(json, AdapterJsonContext.Default.WikiMathsConfig)
            ?? new WikiMathsConfig();
    }

    public static string ResolveDatabaseFilePath(
        string configuredPath,
        string defaultFileName,
        string workingDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(configuredPath);
        var fileName = string.IsNullOrWhiteSpace(defaultFileName) ? "wikimaths.db" : defaultFileName;
        var fullPath = Path.IsPathRooted(configuredPath)
            ? configuredPath
            : Path.Combine(workingDirectory, configuredPath);

        var ext = Path.GetExtension(fullPath);
        if (ext.Equals(".db", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".sqlite", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".sqlite3", StringComparison.OrdinalIgnoreCase))
        {
            return Path.GetFullPath(fullPath);
        }

        return Path.GetFullPath(Path.Combine(fullPath, fileName));
    }

    private static void ValidateNoPlaintextPasswords(JsonElement element, string path)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var prop in element.EnumerateObject())
                {
                    var propPath = string.IsNullOrEmpty(path) ? prop.Name : $"{path}.{prop.Name}";
                    if (IsForbiddenKey(prop.Name) && HasNonEmptyValue(prop.Value))
                    {
                        throw new PlaintextPasswordInConfigException(propPath);
                    }

                    ValidateNoPlaintextPasswords(prop.Value, propPath);
                }
                break;

            case JsonValueKind.Array:
                var idx = 0;
                foreach (var item in element.EnumerateArray())
                {
                    ValidateNoPlaintextPasswords(item, $"{path}[{idx}]");
                    idx++;
                }
                break;
        }
    }

    private static bool IsForbiddenKey(string propertyName)
    {
        var normalized = propertyName.Replace("_", string.Empty).Replace("-", string.Empty);
        return ForbiddenCredentialKeys.Contains(normalized);
    }

    private static bool HasNonEmptyValue(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => false,
        JsonValueKind.String => !string.IsNullOrWhiteSpace(value.GetString()),
        _ => true
    };
}
