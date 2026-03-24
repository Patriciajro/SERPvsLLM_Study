using App.Core.Interfaces;
using App.Core.Services;

namespace App.Diagnostics.Services;

public sealed class ArtifactCaptureService
{
    private readonly IArtifactStore _artifactStore;
    private readonly IDiagnosticSink _diagnosticSink;

    public ArtifactCaptureService(IArtifactStore artifactStore, IDiagnosticSink diagnosticSink)
    {
        _artifactStore = artifactStore;
        _diagnosticSink = diagnosticSink;
    }

    public async Task<string> CaptureHtmlAsync(string runPath, string html, CancellationToken cancellationToken = default)
    {
        var relative = Path.Combine(runPath, "snapshots", $"{DateTime.UtcNow:HHmmssfff}.html");
        var saved = await _artifactStore.SaveTextAsync(relative, html, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"HTML snapshot saved: {relative}", cancellationToken);
        return saved;
    }

    public async Task<string> CaptureScreenshotAsync(string runPath, byte[] image, CancellationToken cancellationToken = default)
    {
        var relative = Path.Combine(runPath, "screenshots", $"{DateTime.UtcNow:HHmmssfff}.png");
        var saved = await _artifactStore.SaveBytesAsync(relative, image, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"Screenshot saved: {relative}", cancellationToken);
        return saved;
    }

    public async Task<string> CaptureJsonAsync(string runPath, string name, string json, CancellationToken cancellationToken = default)
    {
        var relative = Path.Combine(runPath, "json", $"{name}.json");
        var saved = await _artifactStore.SaveTextAsync(relative, json, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"JSON saved: {relative}", cancellationToken);
        return saved;
    }

    public async Task<string> CaptureRunConfigAsync(string runPath, string json, CancellationToken cancellationToken = default)
    {
        var relative = ArtifactPathConventions.RunConfig(runPath);
        var saved = await _artifactStore.SaveTextAsync(relative, json, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"Run config saved: {relative}", cancellationToken);
        return saved;
    }

    public async Task<string> CaptureJobHtmlAsync(
        string runPath,
        Guid jobId,
        int stepSequence,
        string html,
        CancellationToken cancellationToken = default)
    {
        var relative = ArtifactPathConventions.JobHtmlSnapshot(runPath, jobId, stepSequence, DateTimeOffset.UtcNow);
        var saved = await _artifactStore.SaveTextAsync(relative, html, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"HTML snapshot saved: {relative}", cancellationToken);
        return saved;
    }

    public async Task<string> CaptureJobScreenshotAsync(
        string runPath,
        Guid jobId,
        int stepSequence,
        byte[] image,
        CancellationToken cancellationToken = default)
    {
        var relative = ArtifactPathConventions.JobScreenshot(runPath, jobId, stepSequence, DateTimeOffset.UtcNow);
        var saved = await _artifactStore.SaveBytesAsync(relative, image, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"Screenshot saved: {relative}", cancellationToken);
        return saved;
    }

    public async Task<string> CaptureJobJsonAsync(
        string runPath,
        Guid jobId,
        string name,
        int stepSequence,
        string json,
        CancellationToken cancellationToken = default)
    {
        var relative = ArtifactPathConventions.JobJson(runPath, jobId, name, stepSequence);
        var saved = await _artifactStore.SaveTextAsync(relative, json, cancellationToken);
        await _diagnosticSink.WriteAsync("artifact", $"JSON saved: {relative}", cancellationToken);
        return saved;
    }
}
