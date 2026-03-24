using App.Core.Interfaces;
using App.Diagnostics.Services;
using App.Persistence.Services;

namespace App.Tests;

public sealed class ArtifactCaptureServiceTests
{
    [Fact]
    public async Task CaptureRunConfigAsync_SavesCanonicalPath_AndWritesDiagnostic()
    {
        var root = CreateTempDirectory();
        var store = new FileArtifactStore(root);
        var sink = new InMemoryDiagnosticSink();
        var service = new ArtifactCaptureService(store, sink);
        var runPath = Path.Combine("runs", "20260215", "run123");

        var savedPath = await service.CaptureRunConfigAsync(runPath, """{"run":"config"}""");

        Assert.EndsWith(Path.Combine("runs", "20260215", "run123", "config", "run-config.json"), savedPath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(sink.Messages, message => message.Contains("Run config saved:", StringComparison.OrdinalIgnoreCase));
        Assert.True(File.Exists(savedPath));
    }

    [Fact]
    public async Task CaptureJobArtifacts_UseJobScopedDeterministicFolders()
    {
        var root = CreateTempDirectory();
        var store = new FileArtifactStore(root);
        var sink = new InMemoryDiagnosticSink();
        var service = new ArtifactCaptureService(store, sink);
        var runPath = Path.Combine("runs", "20260215", "run123");
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var htmlPath = await service.CaptureJobHtmlAsync(runPath, jobId, 2, "<html></html>");
        var imagePath = await service.CaptureJobScreenshotAsync(runPath, jobId, 2, [1, 2, 3]);
        var jsonPath = await service.CaptureJobJsonAsync(runPath, jobId, "links", 2, """{"links":[]}""");

        Assert.Contains(Path.Combine("jobs", "aaaaaaaabbbbccccddddeeeeeeeeeeee", "snapshots"), htmlPath, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Path.Combine("jobs", "aaaaaaaabbbbccccddddeeeeeeeeeeee", "screenshots"), imagePath, StringComparison.OrdinalIgnoreCase);
        Assert.EndsWith(Path.Combine("jobs", "aaaaaaaabbbbccccddddeeeeeeeeeeee", "json", "links-002.json"), jsonPath, StringComparison.OrdinalIgnoreCase);
        Assert.True(sink.Messages.Count >= 3);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private sealed class InMemoryDiagnosticSink : IDiagnosticSink
    {
        public List<string> Messages { get; } = [];

        public Task WriteAsync(string category, string message, CancellationToken cancellationToken = default)
        {
            Messages.Add($"{category}:{message}");
            return Task.CompletedTask;
        }
    }
}
