using System.Text;
using WikiMaths.Models;
using WikiMaths.Ports.Secondary;

namespace WikiMaths.Cli;

/// <summary>
/// Renders at most 5 lines in place using ANSI cursor control; on Ctrl-C leaves the final output visible with a blank line underneath.
/// </summary>
public sealed class ConsoleProgressDisplay : IProgressObserver
{
    public const int MaxDisplayLines = 5;

    private readonly TextWriter _writer;
    private readonly Func<int> _widthProvider;
    private readonly bool _useAnsiCursorRewrite;
    private readonly object _sync = new();
    private int _renderedLineCount;
    private bool _finalized;

    public ConsoleProgressDisplay(
        TextWriter? writer = null,
        Func<int>? widthProvider = null,
        bool useAnsiCursorRewrite = true)
    {
        _writer = writer ?? Console.Out;
        _widthProvider = widthProvider ?? GetSafeConsoleWidth;
        _useAnsiCursorRewrite = useAnsiCursorRewrite;
    }

    public static IReadOnlyList<string> FormatLines(ScrapeProgressSnapshot snapshot, int maxWidth)
    {
        var width = Math.Max(40, maxWidth);
        var currentTerms = snapshot.CurrentlyScrapingTerms.Count > 0
            ? string.Join(", ", snapshot.CurrentlyScrapingTerms)
            : "(idle)";
        var lastSaved = string.IsNullOrWhiteSpace(snapshot.LastSavedTitle)
            ? "-"
            : snapshot.LastSavedTitle;

        var footer = snapshot.Status switch
        {
            "Cancelled" => "Interrupted (Ctrl-C). Bookmark saved for resume.",
            "Completed" => "Completed. Bookmark and dual SQLite databases updated.",
            _ => "Press Ctrl-C to stop safely and save bookmark."
        };

        var lines = new[]
        {
            Truncate($"WikiMaths [{snapshot.Status}] | Elapsed: {snapshot.Elapsed:hh\\:mm\\:ss}", width),
            Truncate($"Areas covered: {snapshot.AreasCovered} (queued: {snapshot.QueuedAreas}) | Terms covered: {snapshot.TermsCovered} (queued: {snapshot.QueuedTerms})", width),
            Truncate($"Scraping now: {currentTerms}", width),
            Truncate($"Last saved: {lastSaved} | People: {snapshot.PeopleCovered} Pubs: {snapshot.PublicationsCovered} Other: {snapshot.OtherTopicsCovered} Skip: {snapshot.IrrelevanciesSkipped}", width),
            Truncate(footer, width)
        };

        return lines;
    }

    public void OnProgress(ScrapeProgressSnapshot snapshot)
    {
        lock (_sync)
        {
            if (_finalized)
            {
                return;
            }

            Render(snapshot);
        }
    }

    public void OnCompleted(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot)
    {
        lock (_sync)
        {
            Render(finalSnapshot);
            _finalized = true;
        }
    }

    public void OnCancelled(DictionaryBuildSummary summary, ScrapeProgressSnapshot finalSnapshot)
    {
        lock (_sync)
        {
            Render(finalSnapshot);
            _writer.WriteLine();
            _writer.Flush();
            _finalized = true;
        }
    }

    private void Render(ScrapeProgressSnapshot snapshot)
    {
        var lines = FormatLines(snapshot, _widthProvider());
        var sb = new StringBuilder();

        if (_useAnsiCursorRewrite && _renderedLineCount > 0)
        {
            // Move cursor up to the start of the 5-line block
            sb.Append($"\x1b[{_renderedLineCount}A");
        }

        for (var i = 0; i < lines.Count && i < MaxDisplayLines; i++)
        {
            if (_useAnsiCursorRewrite)
            {
                sb.Append("\r\x1b[2K");
            }

            sb.AppendLine(lines[i]);
        }

        _writer.Write(sb.ToString());
        _writer.Flush();
        _renderedLineCount = Math.Min(lines.Count, MaxDisplayLines);
    }

    private static string Truncate(string text, int maxWidth)
    {
        if (text.Length <= maxWidth)
        {
            return text;
        }

        return maxWidth <= 3 ? text[..maxWidth] : text[..(maxWidth - 3)] + "...";
    }

    private static int GetSafeConsoleWidth()
    {
        try
        {
            if (!Console.IsOutputRedirected && Console.WindowWidth > 20)
            {
                return Console.WindowWidth - 1;
            }
        }
        catch
        {
            // Non-interactive terminal
        }

        return 100;
    }
}
