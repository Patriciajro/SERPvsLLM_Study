using App.Core.Services;

namespace App.Tests;

public sealed class ArtifactPathConventionsTests
{
    [Fact]
    public void RunRoot_UsesDateAndRunId()
    {
        var runId = Guid.Parse("11111111-2222-3333-4444-555555555555");
        var started = new DateTimeOffset(2026, 2, 15, 10, 30, 0, TimeSpan.Zero);

        var path = ArtifactPathConventions.RunRoot(runId, started);

        Assert.Contains(Path.Combine("runs", "20260215"), path, StringComparison.Ordinal);
        Assert.Contains("11111111222233334444555555555555", path, StringComparison.Ordinal);
    }

    [Fact]
    public void JobJson_UsesDeterministicNameWithStep()
    {
        var runRoot = Path.Combine("runs", "20260215", "abc");
        var jobId = Guid.Parse("aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee");

        var path = ArtifactPathConventions.JobJson(runRoot, jobId, "step", 7);

        Assert.EndsWith(Path.Combine("jobs", "aaaaaaaabbbbccccddddeeeeeeeeeeee", "json", "step-007.json"), path, StringComparison.Ordinal);
    }
}
