namespace App.Core.Services;

public static class ArtifactPathConventions
{
    public static string RunRoot(Guid runId, DateTimeOffset startedAtUtc)
    {
        return Path.Combine("runs", startedAtUtc.UtcDateTime.ToString("yyyyMMdd"), runId.ToString("N"));
    }

    public static string RunConfig(string runRoot)
    {
        return Path.Combine(runRoot, "config", "run-config.json");
    }

    public static string JobHtmlSnapshot(string runRoot, Guid jobId, int stepSequence, DateTimeOffset capturedAtUtc)
    {
        return Path.Combine(
            runRoot,
            "jobs",
            jobId.ToString("N"),
            "snapshots",
            $"{stepSequence:D3}-{capturedAtUtc.UtcDateTime:HHmmssfff}.html");
    }

    public static string JobScreenshot(string runRoot, Guid jobId, int stepSequence, DateTimeOffset capturedAtUtc)
    {
        return Path.Combine(
            runRoot,
            "jobs",
            jobId.ToString("N"),
            "screenshots",
            $"{stepSequence:D3}-{capturedAtUtc.UtcDateTime:HHmmssfff}.png");
    }

    public static string JobJson(string runRoot, Guid jobId, string name, int stepSequence)
    {
        return Path.Combine(
            runRoot,
            "jobs",
            jobId.ToString("N"),
            "json",
            $"{name}-{stepSequence:D3}.json");
    }
}
