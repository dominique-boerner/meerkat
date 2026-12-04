using System.Net;
using System.Text.Json.Serialization;

namespace Meerkat.Widgets.Git.Providers;

[JsonConverter(typeof(JsonStringEnumConverter<GitProviderKind>))]
public enum GitProviderKind
{
    GitLab,
    GitHub,
}

public enum PipelineStatus
{
    Success,
    Failed,
    Running,

    /// <summary>Queued, scheduled or waiting for a manual action.</summary>
    Waiting,

    /// <summary>Canceled, skipped or not started.</summary>
    Canceled,
}

/// <param name="Id">The identifier the provider's API expects: a numeric id on GitLab, "owner/name" on GitHub.</param>
public sealed record GitProject(string Id, string Name);

/// <summary>A pipeline on GitLab or a workflow run on GitHub.</summary>
public sealed record PipelineRun(
    GitProject Project,
    string Id,
    string Number,
    string Ref,
    string? WorkflowName,
    PipelineStatus Status,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? StartedAt,
    string WebUrl)
{
    /// <summary>
    /// Set on a failed run whose branch is merged into the default branch meanwhile, or whose merge request
    /// is merged: nothing is left to act on.
    /// </summary>
    public bool IsMerged { get; init; }

    /// <summary>Set on a failed run on a tag once the same workflow succeeded on a newer tag.</summary>
    public bool IsSuperseded { get; init; }

    /// <summary>A failure that nothing is left to act on: merged or superseded.</summary>
    public bool IsSettled => IsMerged || IsSuperseded;
}

/// <summary>A pipeline schedule on GitLab or a workflow that runs on a schedule on GitHub.</summary>
/// <param name="NextRunAt">Null where the provider does not tell, or the schedule is switched off.</param>
/// <param name="LastRun">Null as long as the schedule has not run.</param>
/// <param name="WebUrl">The page of the schedule, for when there is no run to open.</param>
public sealed record PipelineSchedule(
    GitProject Project,
    string Id,
    string Name,
    string Ref,
    bool IsActive,
    DateTimeOffset? NextRunAt,
    PipelineRun? LastRun,
    string WebUrl);

/// <summary>A stage on GitLab or a job on GitHub.</summary>
public sealed record PipelineStage(string Name, PipelineStatus Status, string? LogUrl);

/// <summary>A merge request on GitLab or a pull request on GitHub.</summary>
public sealed record ChangeRequest(
    string ProjectName,
    string Reference,
    string Title,
    string Author,
    DateTimeOffset UpdatedAt,
    string WebUrl);

public enum GitFailureKind
{
    Other,

    /// <summary>The access token is missing, expired or revoked.</summary>
    Unauthorized,
    RateLimited,
    Unreachable,
}

public sealed class GitProviderException(GitFailureKind kind, string message, DateTimeOffset? retryAt = null)
    : Exception(message)
{
    public GitFailureKind Kind { get; } = kind;

    /// <summary>For rate limits: when the provider accepts requests again.</summary>
    public DateTimeOffset? RetryAt { get; } = retryAt;

    /// <summary>What the server answered with, where the failure is of no kind of its own; null otherwise.</summary>
    public HttpStatusCode? Status { get; init; }
}
