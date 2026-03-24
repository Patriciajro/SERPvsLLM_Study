using App.Core.Contracts;

namespace App.Core.Interfaces;

public interface IRunOrchestrator
{
    RunOrchestratorResult ContinueJob(RunJob job, bool pauseAtExtractionReview);
    RunOrchestratorResult ResumeCheckpoint(RunJob job);
    RunOrchestratorResult RedoStep(RunJob job);
    RunOrchestratorResult RetryFailedStep(RunJob job);
    RunOrchestratorResult Abort(RunJob job);
}
