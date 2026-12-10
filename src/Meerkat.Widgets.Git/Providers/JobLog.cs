using System.Text.RegularExpressions;

namespace Meerkat.Widgets.Git.Providers;

/// <summary>A job of a run that failed, with the end of what it wrote.</summary>
/// <param name="Name">The name of the job, with its stage on GitLab: "test · unit".</param>
/// <param name="Log">The last lines of its log, cleaned by <see cref="JobLog.Tail"/>; empty if it wrote nothing.</param>
/// <param name="Note">
/// What there is to say about a job that has no log of its own, as a sentence: a job that was to start
/// another pipeline, which could not be read or names nothing that failed. Null for a job with a log.
/// </param>
public sealed record FailedJob(string Name, string Log, string? Note = null)
{
    /// <summary>
    /// Why the provider says the job failed, in a few words, where it says: "script failure" on GitLab,
    /// the step that failed on GitHub. Null where it does not tell.
    /// </summary>
    public string? Reason { get; init; }

    /// <summary>
    /// Lines of the log before its end that speak of an error, with the lines around them, cleaned like
    /// <see cref="Log"/>: the end of a log is often only what was tidied up after the failure. Empty if there are none.
    /// </summary>
    public string Errors { get; init; } = string.Empty;

    /// <summary>A job with what its log says: the end of it, and the errors further up.</summary>
    public static FailedJob WithLog(string name, string log, string? reason = null)
    {
        var (tail, errors) = JobLog.Read(log);
        return new FailedJob(name, tail) { Reason = reason, Errors = errors };
    }
}

/// <summary>
/// Turns the log of a job into the few lines that say why it failed. A log is written for a terminal and
/// may hold what nobody else should read, and what leaves here may be passed on by whoever reads it.
/// </summary>
public static partial class JobLog
{
    public const int DefaultLines = 40;

    /// <summary>How many lines around errors further up are kept at most.</summary>
    public const int DefaultErrorLines = 30;

    /// <summary>Stands where lines between two that are kept were left out.</summary>
    public const string LeftOut = "…";

    private const int MaxLineLength = 300;
    private const int LinesBeforeAnError = 1;
    private const int LinesAfterAnError = 2;
    private const string Hidden = "[hidden]";

    /// <summary>Returns the last lines of a log without colors, timestamps and what looks like a secret.</summary>
    public static string Tail(string log, int lines = DefaultLines) => Read(log, lines, errorLines: 0).Tail;

    /// <summary>
    /// Returns the last lines of a log, and of what stands before them the lines that speak of an
    /// error with the lines around them, the first ones first: the first error is most often the cause
    /// of the others. Both without colors, timestamps and what looks like a secret.
    /// </summary>
    public static (string Tail, string Errors) Read(string log, int lines = DefaultLines, int errorLines = DefaultErrorLines)
    {
        var raw = log.Split('\n');
        var kept = new List<string>();
        var tailStart = raw.Length;
        for (var index = raw.Length - 1; index >= 0 && kept.Count < lines; index--)
        {
            var line = Clean(raw[index]);
            if (line.Length == 0)
            {
                continue;
            }

            kept.Add(Shorten(line));
            tailStart = index;
        }

        kept.Reverse();

        var chosen = new SortedSet<int>();
        for (var index = 0; index < tailStart && chosen.Count < errorLines; index++)
        {
            // Asked of the line as it was written first: most lines of a long log speak of no error, and cleaning costs.
            if (!ErrorWord().IsMatch(raw[index]))
            {
                continue;
            }

            var line = Clean(raw[index]);
            if (!ErrorWord().IsMatch(line) || NoError().IsMatch(line))
            {
                continue;
            }

            for (var near = Math.Max(0, index - LinesBeforeAnError); near <= Math.Min(tailStart - 1, index + LinesAfterAnError); near++)
            {
                chosen.Add(near);
            }
        }

        var errors = new List<string>();
        var last = -1;
        foreach (var index in chosen.Take(errorLines))
        {
            var line = Clean(raw[index]);
            if (line.Length == 0)
            {
                continue;
            }

            if (last >= 0 && index > last + 1)
            {
                errors.Add(LeftOut);
            }

            errors.Add(Shorten(line));
            last = index;
        }

        return (string.Join('\n', kept), string.Join('\n', errors));
    }

    private static string Shorten(string line) => line.Length > MaxLineLength ? line[..MaxLineLength] + " …" : line;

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

    // What tools write where something went wrong, in whatever case.
    [GeneratedRegex(@"(?i)\b(errors?|exception|fatal|panic|traceback|fail(ed|ure|ures)?|denied|refused|not found|cannot|unable to)\b")]
    private static partial Regex ErrorWord();

    // "0 errors", "no failures": a summary that says all is well.
    [GeneratedRegex(@"(?i)\b(0|no) (errors?|failures?|failed|tests? failed)\b|\bfailed: 0\b|\berrors?: 0\b|\bfailures?: 0\b")]
    private static partial Regex NoError();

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
