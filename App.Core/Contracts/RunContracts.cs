namespace App.Core.Contracts;

public sealed record ExtractionLink(string Url, string SourceSystemId, string QueryId, string Lang);

public sealed record JobStep(string Name, bool RequiresLogin, bool IsExtractionStep, int Sequence);

public enum RunJobStatus
{
    Pending,
    Running,
    WaitingForHuman,
    Completed,
    Failed,
    Aborted
}

public sealed class RunJob
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required string SystemId { get; init; }
    public required string QueryId { get; init; }
    public required string Lang { get; init; }
    public required IReadOnlyList<JobStep> Steps { get; init; }
    public int CurrentStepIndex { get; private set; }
    public RunJobStatus Status { get; private set; } = RunJobStatus.Pending;
    public int? LastFailedStepIndex { get; private set; }
    public string? LastFailedStepName { get; private set; }
    public string? LastFailureReason { get; private set; }

    public JobStep? CurrentStep => CurrentStepIndex >= 0 && CurrentStepIndex < Steps.Count ? Steps[CurrentStepIndex] : null;
    public bool IsTerminal => Status is RunJobStatus.Completed or RunJobStatus.Aborted or RunJobStatus.Failed;

    public void Start()
    {
        if (IsTerminal)
        {
            return;
        }

        ClearFailure();
        Status = RunJobStatus.Running;
    }

    public bool ShouldPause(bool pauseAtExtractionReview)
    {
        var step = CurrentStep;
        if (step is null || IsTerminal)
        {
            return false;
        }

        return step.RequiresLogin || (pauseAtExtractionReview && step.IsExtractionStep);
    }

    public void PauseForHuman()
    {
        if (IsTerminal)
        {
            return;
        }

        Status = RunJobStatus.WaitingForHuman;
    }

    public void Advance()
    {
        if (IsTerminal)
        {
            return;
        }

        CurrentStepIndex++;
        ClearFailure();
        Status = CurrentStepIndex >= Steps.Count ? RunJobStatus.Completed : RunJobStatus.Running;
    }

    public void Continue(bool pauseAtExtractionReview)
    {
        if (IsTerminal)
        {
            return;
        }

        var step = CurrentStep;
        if (step is null)
        {
            Status = RunJobStatus.Completed;
            return;
        }

        if (step.RequiresLogin || (pauseAtExtractionReview && step.IsExtractionStep))
        {
            PauseForHuman();
            return;
        }

        Advance();
    }

    public void ResumeFromCheckpoint()
    {
        if (Status != RunJobStatus.WaitingForHuman)
        {
            return;
        }

        CurrentStepIndex++;
        ClearFailure();
        Status = CurrentStepIndex >= Steps.Count ? RunJobStatus.Completed : RunJobStatus.Running;
    }

    public void RedoStep()
    {
        if (CurrentStepIndex > 0)
        {
            CurrentStepIndex--;
        }

        ClearFailure();
        Status = RunJobStatus.Running;
    }

    public void RetryFailedStep()
    {
        if (Status != RunJobStatus.Failed)
        {
            return;
        }

        if (LastFailedStepIndex.HasValue)
        {
            CurrentStepIndex = Math.Clamp(LastFailedStepIndex.Value, 0, Math.Max(0, Steps.Count - 1));
        }
        else if (CurrentStepIndex >= Steps.Count && Steps.Count > 0)
        {
            CurrentStepIndex = Steps.Count - 1;
        }

        Status = RunJobStatus.Running;
    }

    public void RestoreState(
        int currentStepIndex,
        RunJobStatus status,
        int? lastFailedStepIndex = null,
        string? lastFailedStepName = null,
        string? lastFailureReason = null)
    {
        CurrentStepIndex = Math.Clamp(currentStepIndex, 0, Math.Max(0, Steps.Count));
        Status = status;
        LastFailedStepIndex = lastFailedStepIndex;
        LastFailedStepName = lastFailedStepName;
        LastFailureReason = lastFailureReason;

        if (Status == RunJobStatus.Failed && Steps.Count > 0)
        {
            var resolvedFailedIndex = LastFailedStepIndex
                                      ?? ResolveStepIndexByName(LastFailedStepName)
                                      ?? (CurrentStepIndex >= Steps.Count ? Steps.Count - 1 : CurrentStepIndex);
            CurrentStepIndex = Math.Clamp(resolvedFailedIndex, 0, Steps.Count - 1);
            LastFailedStepIndex = CurrentStepIndex;
            LastFailedStepName ??= CurrentStep?.Name;
        }
    }

    public void Abort() => Status = RunJobStatus.Aborted;

    public void Fail(string? reason = null)
    {
        LastFailedStepIndex = CurrentStepIndex;
        LastFailedStepName = CurrentStep?.Name;
        LastFailureReason = reason;
        Status = RunJobStatus.Failed;
    }

    public void ClearFailure()
    {
        LastFailedStepIndex = null;
        LastFailedStepName = null;
        LastFailureReason = null;
    }

    private int? ResolveStepIndexByName(string? stepName)
    {
        if (string.IsNullOrWhiteSpace(stepName))
        {
            return null;
        }

        for (var index = 0; index < Steps.Count; index++)
        {
            if (string.Equals(Steps[index].Name, stepName, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return null;
    }
}
