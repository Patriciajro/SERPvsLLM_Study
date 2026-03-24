using App.Core.Contracts;
using App.Core.Services;

namespace App.Tests;

public sealed class RunOrchestratorTests
{
    private static RunJob CreateJob(bool loginStep = false, bool extractionStep = false)
    {
        return new RunJob
        {
            SystemId = "google",
            QueryId = "q1",
            Lang = "en",
            Steps =
            [
                new JobStep("Step1", loginStep, extractionStep, 0),
                new JobStep("Step2", false, false, 1)
            ]
        };
    }

    [Fact]
    public void ContinueJob_Pauses_OnLoginStep()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob(loginStep: true);

        var result = orchestrator.ContinueJob(job, pauseAtExtractionReview: true);

        Assert.Equal(RunJobStatus.WaitingForHuman, job.Status);
        Assert.Equal(RunJobStatus.WaitingForHuman, result.Status);
        Assert.Equal(0, job.CurrentStepIndex);
    }

    [Fact]
    public void ContinueJob_Pauses_OnExtractionReview_WhenEnabled()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob(extractionStep: true);

        var result = orchestrator.ContinueJob(job, pauseAtExtractionReview: true);

        Assert.Equal(RunJobStatus.WaitingForHuman, job.Status);
        Assert.Contains("Checkpoint", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ContinueJob_Advances_WhenNoPause()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob();

        var result = orchestrator.ContinueJob(job, pauseAtExtractionReview: true);

        Assert.Equal(RunJobStatus.Running, job.Status);
        Assert.Equal(1, job.CurrentStepIndex);
        Assert.Equal("Step1", result.ExecutedStepName);
    }

    [Fact]
    public void ResumeCheckpoint_AdvancesStep()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob(loginStep: true);
        orchestrator.ContinueJob(job, pauseAtExtractionReview: true);

        var result = orchestrator.ResumeCheckpoint(job);

        Assert.Equal(RunJobStatus.Running, job.Status);
        Assert.Equal(1, job.CurrentStepIndex);
        Assert.Contains("resumed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Abort_MovesJobToAborted()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob();

        var result = orchestrator.Abort(job);

        Assert.Equal(RunJobStatus.Aborted, job.Status);
        Assert.Equal(RunJobStatus.Aborted, result.Status);
    }

    [Fact]
    public void ContinueJob_Completes_WhenLastStepAdvances()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob();

        orchestrator.ContinueJob(job, pauseAtExtractionReview: false);
        var result = orchestrator.ContinueJob(job, pauseAtExtractionReview: false);

        Assert.Equal(RunJobStatus.Completed, job.Status);
        Assert.Equal(RunJobStatus.Completed, result.Status);
        Assert.Contains("Job completed", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RedoStep_MovesBackToPreviousStep_AndKeepsRunning()
    {
        var orchestrator = new RunOrchestrator();
        var job = CreateJob();
        orchestrator.ContinueJob(job, pauseAtExtractionReview: false);

        var result = orchestrator.RedoStep(job);

        Assert.Equal(0, job.CurrentStepIndex);
        Assert.Equal(RunJobStatus.Running, job.Status);
        Assert.Equal("Step1", result.ExecutedStepName);
    }
}
