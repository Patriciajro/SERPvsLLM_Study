using App.Core.Contracts;
using App.Persistence.Services;

namespace App.Tests;

public sealed class SqliteRunRepositoryTests
{
    [Fact]
    public async Task SaveAndLoadRun_WithJobsAndStepEvents_Works()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);

        var repository = new SqliteRunRepository(dbPath);

        var run = new RunRecord(
            Guid.NewGuid(),
            Guid.NewGuid(),
            DateTimeOffset.UtcNow,
            null,
            "Running",
            "artifacts/runs/config.json");

        await repository.SaveRunAsync(run);
        var savedRun = await repository.GetRunAsync(run.Id);

        Assert.NotNull(savedRun);
        Assert.Equal(run.Id, savedRun!.Id);
        Assert.Equal(run.ProjectId, savedRun.ProjectId);

        var job = new RunJobRecord(
            Guid.NewGuid(),
            run.Id,
            "google",
            "q1",
            "en",
            RunJobStatus.Running,
            1);

        await repository.SaveRunJobAsync(job);
        var jobs = await repository.ListRunJobsAsync(run.Id);
        Assert.Single(jobs);
        Assert.Equal("google", jobs[0].SystemId);

        var evt = new RunStepEventRecord(
            Guid.NewGuid(),
            job.Id,
            "CapturePage1",
            2,
            "StepCompleted",
            DateTimeOffset.UtcNow,
            "{\"links\":20}");

        await repository.AddStepEventAsync(evt);
        var events = await repository.ListStepEventsAsync(job.Id);
        Assert.Single(events);
        Assert.Equal("StepCompleted", events[0].EventType);

        var seo = new SeoAuditResult(
            "https://example.com/x",
            87.5,
            [new SeoSignal("Title", true, "ok", 20)]);

        await repository.SaveSeoAuditAsync(run.Id, job.Id, seo);
        var seoResults = await repository.ListSeoAuditsAsync(run.Id, job.Id);
        Assert.Single(seoResults);
        Assert.Equal("https://example.com/x", seoResults[0].Url);
        Assert.Equal(87.5, seoResults[0].CompositeScore);
    }

    [Fact]
    public async Task ListRunSummariesByProjectAsync_ReturnsNewestFirstWithCounts()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        var repository = new SqliteRunRepository(dbPath);

        var projectId = Guid.NewGuid();
        var olderRun = new RunRecord(Guid.NewGuid(), projectId, DateTimeOffset.UtcNow.AddHours(-2), null, "Completed", "runs/older/config/run-config.json");
        var newerRun = new RunRecord(Guid.NewGuid(), projectId, DateTimeOffset.UtcNow.AddHours(-1), null, "Running", "runs/newer/config/run-config.json");
        await repository.SaveRunAsync(olderRun);
        await repository.SaveRunAsync(newerRun);

        await repository.SaveRunJobAsync(new RunJobRecord(Guid.NewGuid(), olderRun.Id, "google", "q1", "en", RunJobStatus.Completed, 3));
        await repository.SaveRunJobAsync(new RunJobRecord(Guid.NewGuid(), olderRun.Id, "bing", "q1", "en", RunJobStatus.Failed, 2));
        await repository.SaveRunJobAsync(new RunJobRecord(Guid.NewGuid(), newerRun.Id, "claude", "q2", "pt", RunJobStatus.Running, 1));

        var summaries = await repository.ListRunSummariesByProjectAsync(projectId);

        Assert.Equal(2, summaries.Count);
        Assert.Equal(newerRun.Id, summaries[0].RunId);
        Assert.Equal(1, summaries[0].TotalJobs);
        Assert.Equal(0, summaries[0].CompletedJobs);
        Assert.Equal(0, summaries[0].FailedJobs);
        Assert.Equal(olderRun.Id, summaries[1].RunId);
        Assert.Equal(2, summaries[1].TotalJobs);
        Assert.Equal(1, summaries[1].CompletedJobs);
        Assert.Equal(1, summaries[1].FailedJobs);
    }
}
