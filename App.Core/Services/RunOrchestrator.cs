using App.Core.Contracts;
using App.Core.Interfaces;

namespace App.Core.Services;

public sealed class RunOrchestrator : IRunOrchestrator
{
    public RunOrchestratorResult ContinueJob(RunJob job, bool pauseAtExtractionReview)
    {
        if (job.IsTerminal)
        {
            return new RunOrchestratorResult(job.Status, "Job is already in a terminal state.");
        }

        job.Start();
        var step = job.CurrentStep;

        if (step is null)
        {
            job.Advance();
            return new RunOrchestratorResult(job.Status, "No step remaining.");
        }

        if (job.ShouldPause(pauseAtExtractionReview))
        {
            job.PauseForHuman();
            return new RunOrchestratorResult(job.Status, "Checkpoint reached. Awaiting manual action.", step.Name);
        }

        job.Advance();
        var message = job.Status == RunJobStatus.Completed
            ? $"Step '{step.Name}' completed. Job completed."
            : $"Step '{step.Name}' completed.";

        return new RunOrchestratorResult(job.Status, message, step.Name);
    }

    public RunOrchestratorResult ResumeCheckpoint(RunJob job)
    {
        if (job.Status != RunJobStatus.WaitingForHuman)
        {
            return new RunOrchestratorResult(job.Status, "Job is not waiting for manual checkpoint.");
        }

        var step = job.CurrentStep;
        job.ResumeFromCheckpoint();
        return new RunOrchestratorResult(job.Status, "Checkpoint resumed.", step?.Name);
    }

    public RunOrchestratorResult RedoStep(RunJob job)
    {
        if (job.IsTerminal)
        {
            return new RunOrchestratorResult(job.Status, "Cannot redo a terminal job.");
        }

        job.RedoStep();
        return new RunOrchestratorResult(job.Status, "Step moved back for redo.", job.CurrentStep?.Name);
    }

    public RunOrchestratorResult RetryFailedStep(RunJob job)
    {
        if (job.Status != RunJobStatus.Failed)
        {
            return new RunOrchestratorResult(job.Status, "Job is not in a failed state.");
        }

        var failedStep = job.LastFailedStepName ?? job.CurrentStep?.Name;
        job.RetryFailedStep();
        return new RunOrchestratorResult(job.Status, $"Retrying failed step '{failedStep ?? "N/A"}'.", failedStep);
    }

    public RunOrchestratorResult Abort(RunJob job)
    {
        if (job.IsTerminal)
        {
            return new RunOrchestratorResult(job.Status, "Job is already in a terminal state.");
        }

        job.Abort();
        return new RunOrchestratorResult(job.Status, "Job aborted.");
    }
}
