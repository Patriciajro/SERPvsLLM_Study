using System.Text.Json;
using App.Adapters.Services;
using App.Core.Contracts;

namespace App.Tests;

public sealed class ProjectAdapterResolverTests
{
    [Fact]
    public async Task ResolveForSystemAsync_UsesOverrideAndVersion()
    {
        var root = CreateTempDirectory();
        var defaultPath = Path.Combine(root, "google-serp.adapter.json");
        var overridePath = Path.Combine(root, "google-serp.override.adapter.json");

        await File.WriteAllTextAsync(defaultPath, BuildAdapterJson("google-serp-v1", "google", "1.0.0", "https://default.example"));
        await File.WriteAllTextAsync(overridePath, BuildAdapterJson("google-serp-v2", "google", "2.0.0", "https://override.example"));

        var system = new StudySystem(
            "google",
            "Google",
            SystemType.Serp,
            "https://google.com",
            "google-serp",
            Enabled: true,
            AdapterVersion: "2.0.0",
            AdapterOverridePath: overridePath,
            LastCalibrationAtUtc: DateTimeOffset.UtcNow);

        var resolver = new ProjectAdapterResolver(new AdapterRegistry(new AdapterLoader()), new AdapterLoader());
        var resolved = await resolver.ResolveForSystemAsync(root, system);

        Assert.NotNull(resolved);
        Assert.Equal("2.0.0", resolved!.Version);
        Assert.Equal("https://override.example", resolved.StartUrl);
    }

    [Fact]
    public async Task ResolveForSystemAsync_ReturnsNull_WhenNoAdapterExists()
    {
        var root = CreateTempDirectory();
        var system = new StudySystem(
            "missing",
            "Missing",
            SystemType.Serp,
            "https://example.com",
            "missing-serp",
            AdapterVersion: "1.0.0");

        var resolver = new ProjectAdapterResolver(new AdapterRegistry(new AdapterLoader()), new AdapterLoader());
        var resolved = await resolver.ResolveForSystemAsync(root, system);

        Assert.Null(resolved);
    }

    private static string CreateTempDirectory()
    {
        var path = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(path);
        return path;
    }

    private static string BuildAdapterJson(string adapterId, string systemId, string version, string startUrl)
    {
        var payload = new
        {
            adapterId,
            systemId,
            version,
            startUrl,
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
}
