using System.Text.RegularExpressions;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>A job of a run that failed, with the end of what it wrote.</summary>
/// <param name="Name">The name of the job, with its stage on GitLab: "test · unit".</param>
/// <param name="Log">The last lines of its log, cleaned by <see cref="JobLog.Tail"/>; empty if it wrote nothing.</param>
/// <param name="Note">
/// What there is to say about a job that has no log of its own, as a sentence: a job that was to start
/// another pipeline, which could not be read or names nothing that failed. Null for a job with a log.
/// </param>
public sealed record FailedJob(string Name, string Log, string? Note = null);

/// <summary>
/// Turns the log of a job into the few lines that say why it failed. A log is written for a terminal and
/// may hold what nobody else should read, and what leaves here may be passed on by whoever reads it.
/// </summary>
public static partial class JobLog
{
    public const int DefaultLines = 40;

    private const int MaxLineLength = 300;
    private const string Hidden = "[hidden]";

    /// <summary>Returns the last lines of a log without colors, timestamps and what looks like a secret.</summary>
    public static string Tail(string log, int lines = DefaultLines)
    {
        var kept = new List<string>();
        foreach (var raw in log.Split('\n').Reverse())
        {
            var line = Clean(raw);
            if (line.Length == 0)
            {
                continue;
            }

            kept.Add(line.Length > MaxLineLength ? line[..MaxLineLength] + " …" : line);
            if (kept.Count == lines)
            {
                break;
            }
        }

        kept.Reverse();
        return string.Join('\n', kept);
    }

    private static string Clean(string line)
    {
        // A carriage return overwrites the line in a terminal, as progress bars do; what was written last stays.
        line = line.TrimEnd('\r');
        var overwritten = line.LastIndexOf('\r');
        if (overwritten >= 0)
        {
            line = line[(overwritten + 1)..];
        }

        line = AnsiSequence().Replace(line, string.Empty);
        line = GitLabSection().Replace(line, string.Empty);
        line = GitHubTimestamp().Replace(line, string.Empty);
        line = GitHubCommand().Replace(line, string.Empty);
        line = KnownToken().Replace(line, Hidden);
        line = Authorization().Replace(line, match => $"{match.Groups[1].Value}{Hidden}");
        line = Assignment().Replace(line, match => $"{match.Groups[1].Value}{Hidden}");
        line = UrlCredentials().Replace(line, match => $"{match.Groups[1].Value}{Hidden}@");
        return line.TrimEnd();
    }

    [GeneratedRegex(@"\x1B\[[0-9;?]*[A-Za-z]")]
    private static partial Regex AnsiSequence();

    // "section_start:1700000000:step_script" folds a part of the log on GitLab's page.
    [GeneratedRegex(@"section_(start|end):\d+:[^\s\x1B]*")]
    private static partial Regex GitLabSection();

    // GitHub puts the time before every line: "2026-12-02T13:55:01.1234567Z npm ERR! ...".
    [GeneratedRegex(@"^﻿?\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}\.\d+Z ")]
    private static partial Regex GitHubTimestamp();

    // "##[error]Process completed with exit code 1." keeps its text.
    [GeneratedRegex(@"^##\[(error|warning|notice|group|endgroup|command|debug|section)\]")]
    private static partial Regex GitHubCommand();

    // Tokens that say what they are by how they start: GitLab, GitHub, AWS, Slack, npm, and JSON Web Tokens.
    [GeneratedRegex(@"\b(glpat-[\w-]{20,}|gh[pousr]_\w{30,}|github_pat_\w{30,}|AKIA[0-9A-Z]{16}|xox[baprs]-[\w-]{10,}|npm_\w{30,}|eyJ[\w-]{10,}\.[\w-]{10,}\.[\w-]{10,})")]
    private static partial Regex KnownToken();

    [GeneratedRegex(@"(?i)\b((?:authorization|private-token|x-api-key)\s*[:=]\s*(?:bearer\s+|basic\s+|token\s+)?)\S+")]
    private static partial Regex Authorization();

    // "DB_PASSWORD=..." and "api_key: ...", whatever stands before the telling word.
    [GeneratedRegex(@"(?i)\b([\w.-]*(?:password|passwd|secret|token|api[_-]?key|access[_-]?key)[\w.-]*\s*[=:]\s*)(?!\[hidden\])[""']?[^\s""']+[""']?")]
    private static partial Regex Assignment();

    // "https://user:password@host/..."
    [GeneratedRegex(@"(?i)\b([a-z][a-z0-9+.-]*://[^\s/:@]+:)[^\s/@]+@")]
    private static partial Regex UrlCredentials();
}
