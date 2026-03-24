using System.Text.Json;
using App.Core.Contracts;
using App.Core.Services;
using App.Persistence.Services;
using App.SeoAudit.Services;

namespace App.Tests;

public sealed class RunCsvExportServiceTests
{
    [Fact]
    public async Task ExportAsync_WritesCsvBundleFiles()
    {
        var dbPath = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", $"{Guid.NewGuid():N}.db");
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        var repository = new SqliteRunRepository(dbPath);
        var artifactRoot = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"), "artifacts");
        var artifactStore = new FileArtifactStore(artifactRoot);

        var runId = Guid.NewGuid();
        var jobId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        await artifactStore.SaveTextAsync("runs/x/config/run-config.json", JsonSerializer.Serialize(new ProjectDefinition(
            projectId,
            "Test Project",
            "test-project",
            null,
            artifactRoot,
            "en-US",
            "UTC",
            1,
            "system-first",
            false,
            false,
            [],
            [new QuerySpec("q1", "best noise cancelling headphones 2025", "en", null, [], 2, 20, " show 20 results")],
            new DownloadProfile("default", "wget", [], [], 512, 2, 30, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow)));
        await repository.SaveRunAsync(new RunRecord(runId, projectId, DateTimeOffset.UtcNow, null, "Pending", "runs/x/config/run-config.json"));
        await repository.SaveRunJobAsync(new RunJobRecord(jobId, runId, "google", "q1", "en", RunJobStatus.Running, 1));
        await repository.AddStepEventAsync(new RunStepEventRecord(Guid.NewGuid(), jobId, "SubmitQuery", 1, "StepCompleted", DateTimeOffset.UtcNow, "{\"ok\":true}"));
        await repository.SaveSeoAuditAsync(runId, jobId, new SeoAuditResult("https://example.com", 88.5, [new SeoSignal("title", true, "ok", 20)]));

        var service = new RunCsvExportService(repository, artifactStore);
        var output = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        var exportedPath = await service.ExportAsync(runId, output);

        Assert.Equal(output, exportedPath);
        Assert.True(File.Exists(Path.Combine(output, "runs.csv")));
        Assert.True(File.Exists(Path.Combine(output, "run_jobs.csv")));
        Assert.True(File.Exists(Path.Combine(output, "queries.csv")));
        Assert.True(File.Exists(Path.Combine(output, "run_step_events.csv")));
        Assert.True(File.Exists(Path.Combine(output, "seo_audits.csv")));
    }
}
