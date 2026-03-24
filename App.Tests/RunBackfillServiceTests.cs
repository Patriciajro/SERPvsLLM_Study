using System.Text.Json;
using App.Core.Contracts;
using App.Core.Services;
using App.Diagnostics.Services;
using App.Downloader.Services;
using App.Persistence.Services;
using App.SeoAudit.Services;

namespace App.Tests;

public sealed class RunBackfillServiceTests
{
    [Fact]
    public async Task BackfillFromSavedLinksAsync_FailsGracefully_WhenNoReusableLinksExist()
    {
        var root = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        var dbPath = Path.Combine(root, "study.db");
        var artifactsRoot = Path.Combine(root, "artifacts");
        var diagnosticsRoot = Path.Combine(root, "diagnostics");

        var repository = new SqliteRunRepository(dbPath);
        var artifactStore = new FileArtifactStore(artifactsRoot);
        var diagnosticSink = new FileDiagnosticSink(diagnosticsRoot);
        var service = new RunBackfillService(
            repository,
            artifactStore,
            new LinkExtractionService(),
            new StudyUrlFilterService(),
            new WgetDownloadService(),
            new OfflineSeoAnalyzer(),
            diagnosticSink);

        var runId = Guid.NewGuid();
        var projectId = Guid.NewGuid();
        var startedAt = DateTimeOffset.UtcNow;
        var runPath = ArtifactPathConventions.RunRoot(runId, startedAt);
        var configRelative = ArtifactPathConventions.RunConfig(runPath);

        var project = new ProjectDefinition(
            projectId,
            "Test",
            "test",
            "desc",
            root,
            "en-US",
            "UTC",
            1,
            "system-first",
            false,
            false,
            [new StudySystem("google", "Google", SystemType.Serp, "https://google.com", "google-serp")],
            [new QuerySpec("q1", "best headphones", "en", null, [], 1, 20, " urls only")],
            new DownloadProfile("wget", "wget", [], [], 512, 2, 10, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            startedAt,
            startedAt);

        await artifactStore.SaveTextAsync(configRelative, JsonSerializer.Serialize(project));
        await repository.SaveRunAsync(new RunRecord(runId, projectId, startedAt, null, "Completed", configRelative));

        var jobId = Guid.NewGuid();
        await repository.SaveRunJobAsync(new RunJobRecord(jobId, runId, "google", "q1", "en", RunJobStatus.Completed, 3));

        var extractionRelative = ArtifactPathConventions.JobJson(runPath, jobId, "extraction-raw-page-1", 3);
        await artifactStore.SaveTextAsync(extractionRelative, JsonSerializer.Serialize(new
        {
            page = 1,
            raw = "no links here",
            links_found = 0,
            at_utc = DateTimeOffset.UtcNow
        }));

        var result = await service.BackfillFromSavedLinksAsync(runId);

        Assert.Equal(1, result.TotalJobs);
        Assert.Equal(0, result.SuccessfulJobs);
        Assert.Equal(1, result.FailedJobs);
        Assert.Single(result.Jobs);
        Assert.Contains("No reusable extracted links", result.Jobs[0].Message, StringComparison.OrdinalIgnoreCase);
    }
}
