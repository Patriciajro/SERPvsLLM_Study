using System.Text.Json;
using App.Adapters.Services;

namespace App.Tests;

public sealed class AdapterRegistryTests
{
    [Fact]
    public async Task ResolvePathAsync_UsesOverride_WhenFileExists()
    {
        var root = CreateTempDirectory();
        var overridePath = Path.Combine(root, "override.adapter.json");
        await File.WriteAllTextAsync(overridePath, BuildAdapterJson("override-v1", "override", "1.0.0"));

        var registry = new AdapterRegistry(new AdapterLoader());
        var resolved = await registry.ResolvePathAsync(root, "google-serp", "1.0.0", overridePath);

        Assert.Equal(overridePath, resolved);
    }

    [Fact]
    public async Task ResolvePathAsync_FindsByKeyAndVersion()
    {
        var root = CreateTempDirectory();
        var v1 = Path.Combine(root, "google-serp.adapter.json");
        var v2 = Path.Combine(root, "google-serp-v2.adapter.json");

        await File.WriteAllTextAsync(v1, BuildAdapterJson("google-serp-v1", "google", "1.0.0"));
        await File.WriteAllTextAsync(v2, BuildAdapterJson("google-serp-v2", "google", "2.0.0"));

        var registry = new AdapterRegistry(new AdapterLoader());
        var resolved = await registry.ResolvePathAsync(root, "google-serp-v2", "2.0.0", null);

        Assert.Equal(v2, resolved);
    }

    [Fact]
    public async Task ScanAsync_ReturnsRegistryEntries()
    {
        var root = CreateTempDirectory();
        var path = Path.Combine(root, "bing-serp.adapter.json");
        await File.WriteAllTextAsync(path, BuildAdapterJson("bing-serp-v1", "bing", "1.0.0"));

        var registry = new AdapterRegistry(new AdapterLoader());
        var entries = await registry.ScanAsync(root);

        Assert.Single(entries);
        Assert.Equal("bing-serp", entries[0].AdapterKey);
        Assert.Equal("1.0.0", entries[0].Version);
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
}
