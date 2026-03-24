namespace App.Core.Contracts;

public sealed record RunOrchestratorResult(
    RunJobStatus Status,
    string Message,
    string? ExecutedStepName = null);
