namespace App.Core.Contracts;

public sealed record RunRecord(
    Guid Id,
    Guid ProjectId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? EndedAtUtc,
    string Status,
    string ConfigSnapshotPath);

public sealed record RunSummaryRecord(
    Guid RunId,
    Guid ProjectId,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? EndedAtUtc,
    string Status,
    int TotalJobs,
    int CompletedJobs,
    int FailedJobs);

public sealed record RunJobRecord(
    Guid Id,
    Guid RunId,
    string SystemId,
    string QueryId,
    string Lang,
    RunJobStatus Status,
    int CurrentStepIndex,
    int? LastFailedStepIndex = null,
    string? LastFailedStepName = null,
    string? LastFailureReason = null);

public sealed record HistoricalRunJobStateRecord(
    Guid JobId,
    Guid RunId,
    string SystemId,
    string QueryId,
    string Lang,
    RunJobStatus Status,
    int CurrentStepIndex,
    int? LastFailedStepIndex,
    string? LastFailedStepName,
    string? LastFailureMessage,
    DateTimeOffset? LastEventAtUtc);

public sealed record RunStepEventRecord(
    Guid Id,
    Guid JobId,
    string StepName,
    int Sequence,
    string EventType,
    DateTimeOffset AtUtc,
    string? PayloadJson);
