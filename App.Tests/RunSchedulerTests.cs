using App.Core.Contracts;
using App.Core.Services;

namespace App.Tests;

public sealed class RunSchedulerTests
{
    [Fact]
    public void BuildJobs_SystemFirst_CreatesExpectedCount()
    {
        var project = new ProjectDefinition(
            Guid.NewGuid(),
            "Test",
            "test",
            null,
            "c:/tmp",
            "en-US",
            "UTC",
            1,
            "system-first",
            true,
            true,
            [new StudySystem("google", "Google", SystemType.Serp, "https://google.com", "google-serp")],
            [new QuerySpec("q1", "best", "en", null, [], 2, 20, " links")],
            new DownloadProfile("Minimal", "wget", [], [], 100, 2, 50, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        var scheduler = new RunScheduler();
        var jobs = scheduler.BuildJobs(project);

        Assert.Single(jobs);
        Assert.Equal(4, jobs[0].Steps.Count);
    }

    [Fact]
    public void BuildJobs_QueryFirst_OrdersJobsByQueryThenSystem()
    {
        var project = BuildProject(
            schedulingOrder: "query-first",
            systems:
            [
                new StudySystem("google", "Google", SystemType.Serp, "https://google.com", "google-serp"),
                new StudySystem("chatgpt", "ChatGPT", SystemType.Llm, "https://chatgpt.com", "chatgpt-web")
            ],
            queries:
            [
                new QuerySpec("q1", "best", "en", null, [], 2, 20, " links"),
                new QuerySpec("q2", "melhores", "pt-PT", null, [], 2, 20, " links")
            ]);

        var scheduler = new RunScheduler();
        var jobs = scheduler.BuildJobs(project);

        Assert.Equal(4, jobs.Count);
        Assert.Equal(("google", "q1"), (jobs[0].SystemId, jobs[0].QueryId));
        Assert.Equal(("chatgpt", "q1"), (jobs[1].SystemId, jobs[1].QueryId));
        Assert.Equal(("google", "q2"), (jobs[2].SystemId, jobs[2].QueryId));
        Assert.Equal(("chatgpt", "q2"), (jobs[3].SystemId, jobs[3].QueryId));
    }

    [Fact]
    public void BuildJobs_SerpPagesAboveTwo_AddsCaptureStepsPerPage()
    {
        var project = BuildProject(
            schedulingOrder: "system-first",
            systems:
            [
                new StudySystem("google", "Google", SystemType.Serp, "https://google.com", "google-serp")
            ],
            queries:
            [
                new QuerySpec("q1", "best", "en", null, [], 4, 20, " links")
            ]);

        var scheduler = new RunScheduler();
        var jobs = scheduler.BuildJobs(project);

        Assert.Single(jobs);
        Assert.Equal(["Navigate", "SubmitQuery", "CapturePage1", "CapturePage2", "CapturePage3", "CapturePage4"], jobs[0].Steps.Select(s => s.Name));
    }

    private static ProjectDefinition BuildProject(
        string schedulingOrder,
        IReadOnlyList<StudySystem> systems,
        IReadOnlyList<QuerySpec> queries)
    {
        return new ProjectDefinition(
            Guid.NewGuid(),
            "Test",
            "test",
            null,
            "c:/tmp",
            "en-US",
            "UTC",
            1,
            schedulingOrder,
            true,
            true,
            systems,
            queries,
            new DownloadProfile("Minimal", "wget", [], [], 100, 2, 50, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
    }
}
