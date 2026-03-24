using App.Core.Contracts;
using App.Core.Services;

namespace App.Tests;

public sealed class EnvironmentPreflightServiceTests
{
    [Fact]
    public void Run_ReturnsWritableRootAndConfiguredWgetChecks()
    {
        var root = Path.Combine(Path.GetTempPath(), "retrievalstudy-tests", Guid.NewGuid().ToString("N"));
        var wget = Path.Combine(root, "wget.exe");
        Directory.CreateDirectory(root);
        File.WriteAllText(wget, "stub");

        var project = new ProjectDefinition(
            Guid.NewGuid(),
            "Test",
            "test",
            null,
            root,
            "en-US",
            "UTC",
            1,
            "system-first",
            true,
            true,
            [],
            [],
            new DownloadProfile("Minimal", wget, [], [], 100, 1, 10, "sha256"),
            new SeoWeights(20, 20, 20, 15, 15, 10),
            DateTimeOffset.UtcNow,
            DateTimeOffset.UtcNow);

        var service = new EnvironmentPreflightService();
        var results = service.Run(project);

        Assert.Contains(results, r => r.CheckId == "project_root_writable" && r.Passed);
        Assert.Contains(results, r => r.CheckId == "wget_available" && r.Passed);
    }
}
