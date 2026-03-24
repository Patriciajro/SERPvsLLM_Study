using System.Text.Json;
using App.Adapters.Services;
using App.Core.Contracts;
using App.Core.Interfaces;

namespace App.Tests;

public sealed class AdapterPreflightServiceTests
{
    [Fact]
    public async Task ValidateEnabledSystemsAsync_ReportsValidAndReady()
    {
        var adaptersRoot = CreateTempDirectory();
        var adapterPath = Path.Combine(adaptersRoot, "google-serp.adapter.json");
        await File.WriteAllTextAsync(adapterPath, BuildAdapterJson("google-serp-v1", "google", "1.0.0"));

        var project = BuildProject(new StudySystem(
            "google",
            "Google",
            SystemType.Serp,
            "https://google.com",
            "google-serp",
            AdapterVersion: "1.0.0"));

        var service = CreateService();
        var results = await service.ValidateEnabledSystemsAsync(project, adaptersRoot, _ => new ReadyHost(), includeReadyCheck: true);

        Assert.Contains(results, r => r.CheckId == "adapter_schema_google" && r.Passed);
        Assert.Contains(results, r => r.CheckId == "adapter_ready_google" && r.Passed);
    }

    [Fact]
    public async Task ValidateEnabledSystemsAsync_ReportsMissingAdapter()
    {
        var adaptersRoot = CreateTempDirectory();
        var project = BuildProject(new StudySystem(
            "google",
            "Google",
            SystemType.Serp,
            "https://google.com",
            "google-serp",
            AdapterVersion: "1.0.0"));

        var service = CreateService();
        var results = await service.ValidateEnabledSystemsAsync(project, adaptersRoot, _ => null, includeReadyCheck: true);

        Assert.Contains(results, r => r.CheckId == "adapter_resolve_google" && !r.Passed);
    }

    private static AdapterPreflightService CreateService()
    {
        var loader = new AdapterLoader();
        return new AdapterPreflightService(
            new ProjectAdapterResolver(new AdapterRegistry(loader), loader),
            new AdapterSchemaValidator(),
            new AdapterExecutionEngine());
    }

    private static ProjectDefinition BuildProject(StudySystem system)
    {
        return new ProjectDefinition(
            Guid.NewGuid(),
            "Test",
            "test",
            null,
            Path.GetTempPath(),
            "en-US",
            "UTC",
            1,
            "system-first",
            true,
            true,
            [system],
            [],
            new DownloadProfile("Minimal", "wget", [], [], 100, 1, 10, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string BuildAdapterJson(string adapterId, string systemId, string version)
    {
        var payload = new
        {
            adapterId,
            systemId,
            version,
            startUrl = "https://example.com",
            steps = new[]
            {
                new
                {
                    name = "Search",
                    action = "type",
                    selector = "input[name='q']",
                    requiresLogin = false,
                    isExtractionStep = false
                }
            },
            extraction = new
            {
                resultContainerSelector = "#results",
                linkSelector = "#results a[href]",
                nextPageSelector = "#next",
                expectedMinLinks = 20
            },
            scripts = new Dictionary<string, string>()
        };

        return JsonSerializer.Serialize(payload);
    }

    private sealed class ReadyHost : IWebTabHost
    {
        public string SystemId => "ready";

        public Task NavigateAsync(string url, CancellationToken cancellationToken = default) => Task.CompletedTask;

        public Task<string> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default) =>
            Task.FromResult("true");

        public Task<string> CaptureHtmlAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult("<html />");

        public Task<byte[]> CaptureScreenshotAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult(Array.Empty<byte>());
    }
}
