using System.Text.Json;
using App.Core.Contracts;
using App.Core.Services;
using App.Persistence.Services;
using App.SeoAudit.Services;
using ClosedXML.Excel;

namespace App.Tests;

public sealed class RunExcelExportServiceTests
{
    [Fact]
    public async Task ExportAsync_WritesExcelWorkbook()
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

        var service = new RunExcelExportService(repository, artifactStore);
        var outputFolder = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        var exportedFile = await service.ExportAsync(runId, outputFolder);

        Assert.True(File.Exists(exportedFile));
        Assert.EndsWith(".xlsx", exportedFile, StringComparison.OrdinalIgnoreCase);
        using var workbook = new XLWorkbook(exportedFile);
        Assert.NotNull(workbook.Worksheet("Model_Inclusion"));
        Assert.NotNull(workbook.Worksheet("Chapter_Tables"));
    }
}
