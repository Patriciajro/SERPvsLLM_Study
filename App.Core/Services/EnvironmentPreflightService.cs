using App.Core.Contracts;

namespace App.Core.Services;

public sealed class EnvironmentPreflightService
{
    public IReadOnlyList<PreflightCheckResult> Run(ProjectDefinition project)
    {
        var results = new List<PreflightCheckResult>
        {
            CheckProjectRoot(project.RootFolder),
            CheckWget(project.Download.WgetPath),
            CheckRipBat(project.Download.RipBatPath, project.Download.UseRipBatPrimary)
        };

        return results;
    }

    private static PreflightCheckResult CheckProjectRoot(string path)
    {
        try
        {
            Directory.CreateDirectory(path);
            var probeFile = Path.Combine(path, ".preflight-write-test");
            File.WriteAllText(probeFile, "ok");
            File.Delete(probeFile);
            return new PreflightCheckResult("project_root_writable", true, PreflightSeverity.Info, $"Project root is writable: {path}");
        }
        catch (Exception ex)
        {
            return new PreflightCheckResult("project_root_writable", false, PreflightSeverity.Error, $"Project root not writable: {ex.Message}");
        }
    }

    private static PreflightCheckResult CheckWget(string? configuredPath)
    {
        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            if (File.Exists(configuredPath) || IsCommandOnPath(configuredPath))
            {
                return new PreflightCheckResult("wget_available", true, PreflightSeverity.Info, $"wget available via configured path: {configuredPath}");
            }

            return new PreflightCheckResult("wget_available", false, PreflightSeverity.Error, $"Configured wget path not found: {configuredPath}");
        }

        var available = IsCommandOnPath("wget");
        return available
            ? new PreflightCheckResult("wget_available", true, PreflightSeverity.Info, "wget found on PATH.")
            : new PreflightCheckResult("wget_available", false, PreflightSeverity.Warning, "wget not found on PATH.");
    }

    private static PreflightCheckResult CheckRipBat(string? ripBatPath, bool useRipBatPrimary)
    {
        if (!useRipBatPrimary)
        {
            return new PreflightCheckResult("rip_bat_available", true, PreflightSeverity.Info, "rip.bat primary mode disabled.");
        }

        if (string.IsNullOrWhiteSpace(ripBatPath))
        {
            return new PreflightCheckResult("rip_bat_available", false, PreflightSeverity.Warning, "rip.bat primary mode enabled but path is empty.");
        }

        if (!File.Exists(ripBatPath))
        {
            return new PreflightCheckResult("rip_bat_available", false, PreflightSeverity.Warning, $"rip.bat not found: {ripBatPath}");
        }

        return new PreflightCheckResult("rip_bat_available", true, PreflightSeverity.Info, $"rip.bat available: {ripBatPath}");
    }

    private static bool IsCommandOnPath(string command)
    {
        if (command.Contains(Path.DirectorySeparatorChar) || command.Contains(Path.AltDirectorySeparatorChar))
        {
            return File.Exists(command);
        }

        var pathEnv = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrWhiteSpace(pathEnv))
        {
            return false;
        }

        var extensions = OperatingSystem.IsWindows()
            ? new[] { string.Empty, ".exe", ".cmd", ".bat" }
            : new[] { string.Empty };

        foreach (var segment in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var ext in extensions)
            {
                var candidate = Path.Combine(segment.Trim(), command + ext);
                if (File.Exists(candidate))
                {
                    return true;
                }
            }
        }

        return false;
    }
}
