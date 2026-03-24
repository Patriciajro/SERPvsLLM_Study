using App.Core.Contracts;
using App.Core.Services;

namespace App.Tests;

public sealed class ProjectPackageServiceTests
{
    [Fact]
    public async Task ExportAndImport_RoundTrip_Works()
    {
        var root = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        var adapters = Path.Combine(root, "adapters");
        Directory.CreateDirectory(adapters);
        File.WriteAllText(Path.Combine(adapters, "google-serp.adapter.json"), "{}");

        var project = BuildProject();
        var zipPath = Path.Combine(root, "pkg.zip");
        var service = new ProjectPackageService();

        await service.ExportAsync(project, adapters, zipPath);
        var imported = await service.ImportAsync(zipPath);

        Assert.NotNull(imported);
        Assert.Equal(project.Name, imported!.Name);
        Assert.True(File.Exists(zipPath));
    }

    [Fact]
    public void Merge_CombinesSystemsAndQueries()
    {
        var now = DateTimeOffset.UtcNow;
        var current = BuildProject();
        var imported = current with
        {
            Systems =
            [
                new StudySystem("google", "Google", SystemType.Serp, "https://google.com", "google-serp"),
                new StudySystem("bing", "Bing", SystemType.Serp, "https://bing.com", "bing-serp")
            ],
            Queries =
            [
                new QuerySpec("q1", "best", "en", null, [], 2, 20, " links"),
                new QuerySpec("q2", "melhores", "pt-PT", null, [], 2, 20, " links")
            ],
            UpdatedAtUtc = now
        };

        var service = new ProjectPackageService();
        var merged = service.Merge(current, imported);

        Assert.Equal(2, merged.Systems.Count);
        Assert.Equal(2, merged.Queries.Count);
    }

    private static ProjectDefinition BuildProject()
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
            [new StudySystem("google", "Google", SystemType.Serp, "https://google.com", "google-serp", AdapterVersion: "1.0.0")],
            [new QuerySpec("q1", "best", "en", null, [], 2, 20, " links")],
            new DownloadProfile("Minimal", "wget", [], [], 100, 1, 10, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);
    }
}
