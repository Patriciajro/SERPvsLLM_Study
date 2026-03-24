using System.Diagnostics;
using System.Text;
using System.Text.Json;
using App.Core.Contracts;

namespace App.Downloader.Services;

public sealed class WgetDownloadService
{
    public async Task<DownloadResult> RunAsync(DownloadRequest request, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(request.OutputFolder);

        var manifestPath = Path.Combine(request.OutputFolder, "download-manifest.json");
        var logPath = Path.Combine(request.OutputFolder, "wget.log");
        var mirrorFolder = Path.Combine(request.OutputFolder, "mirror");

        var manifest = new
        {
            run_id = request.RunId,
            created_at_utc = DateTimeOffset.UtcNow,
            request.Profile,
            urls = request.Urls
        };

        await File.WriteAllTextAsync(manifestPath, JsonSerializer.Serialize(manifest, new JsonSerializerOptions { WriteIndented = true }), cancellationToken);

        var urlListPath = Path.Combine(request.OutputFolder, "urls.txt");
        await File.WriteAllLinesAsync(urlListPath, request.Urls, cancellationToken);

        var ripBatPath = ResolveRipBatPath(request.Profile);
        if (request.Profile.UseRipBatPrimary && !string.IsNullOrWhiteSpace(ripBatPath))
        {
            var ripPath = ripBatPath.Trim();
            if (File.Exists(ripPath))
            {
                var ripArgs = BuildRipBatArgs(urlListPath, mirrorFolder, logPath);
                var ripResult = await RunProcessAsync(
                    ripPath,
                    ripArgs,
                    request.OutputFolder,
                    logPath,
                    request.RunId,
                    manifestPath,
                    mirrorFolder,
                    "rip.bat",
                    cancellationToken);

                if (ripResult.Success)
                {
                    return ripResult;
                }
            }
        }

        var wgetPath = ResolveWgetPath(request.Profile);
        var args = BuildArgs(request.Profile, request.Urls, urlListPath, mirrorFolder, logPath, includeMaxFileSize: true);
        var result = await RunProcessAsync(
            wgetPath,
            args,
            request.OutputFolder,
            logPath,
            request.RunId,
            manifestPath,
            mirrorFolder,
            "wget",
            cancellationToken);

        // Some bundled wget builds don't support --max-filesize.
        if (!result.Success && LogContainsOptionError(logPath, "--max-filesize"))
        {
            var fallbackArgs = BuildArgs(request.Profile, request.Urls, urlListPath, mirrorFolder, logPath, includeMaxFileSize: false);
            return await RunProcessAsync(
                wgetPath,
                fallbackArgs,
                request.OutputFolder,
                logPath,
                request.RunId,
                manifestPath,
                mirrorFolder,
                "wget",
                cancellationToken);
        }

        return result;
    }

    private static string ResolveWgetPath(DownloadProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.WgetPath))
        {
            var configured = profile.WgetPath.Trim();
            if (File.Exists(configured))
            {
                return configured;
            }

            var hasDirectory = configured.Contains(Path.DirectorySeparatorChar) || configured.Contains(Path.AltDirectorySeparatorChar);
            var isCommandAlias = !hasDirectory &&
                                 (string.Equals(configured, "wget", StringComparison.OrdinalIgnoreCase) ||
                                  string.Equals(configured, "wget.exe", StringComparison.OrdinalIgnoreCase));
            if (isCommandAlias)
            {
                var discovered = DiscoverBundledTool("wget.exe");
                return string.IsNullOrWhiteSpace(discovered) ? configured : discovered;
            }

            return configured;
        }

        var discoveredDefault = DiscoverBundledTool("wget.exe");
        return string.IsNullOrWhiteSpace(discoveredDefault) ? "wget" : discoveredDefault;
    }

    private static string? ResolveRipBatPath(DownloadProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.RipBatPath))
        {
            var configured = profile.RipBatPath.Trim();
            if (File.Exists(configured))
            {
                return configured;
            }
        }

        return DiscoverBundledTool("rip.bat");
    }

    private static string? DiscoverBundledTool(string fileName)
    {
        var roots = new[]
        {
            AppContext.BaseDirectory,
            Directory.GetCurrentDirectory()
        };

        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var current = root;
            for (var i = 0; i < 8 && !string.IsNullOrWhiteSpace(current); i++)
            {
                var candidate1 = Path.Combine(current, "Wget", fileName);
                if (File.Exists(candidate1))
                {
                    return candidate1;
                }

                var candidate2 = Path.Combine(current, "RetrievalStudy", "Wget", fileName);
                if (File.Exists(candidate2))
                {
                    return candidate2;
                }

                var parent = Directory.GetParent(current);
                current = parent?.FullName ?? string.Empty;
            }
        }

        return null;
    }

    private static string BuildArgs(
        DownloadProfile profile,
        IReadOnlyList<string> urls,
        string urlListPath,
        string mirrorFolder,
        string logPath,
        bool includeMaxFileSize)
    {
        var sb = new StringBuilder();
        sb.Append("--input-file=\"").Append(urlListPath).Append("\" ");
        sb.Append("--directory-prefix=\"").Append(mirrorFolder).Append("\" ");
        sb.Append("--continue --timestamping --adjust-extension --convert-links --page-requisites ");
        sb.Append("--tries=").Append(profile.RetryCount).Append(' ');
        sb.Append("--limit-rate=").Append(profile.RateLimitKbps).Append("k ");
        if (includeMaxFileSize)
        {
            sb.Append("--max-filesize=").Append(profile.MaxDownloadMegabytes).Append("m ");
        }

        var effectiveAllowDomains = BuildEffectiveAllowDomains(profile.AllowDomains, urls);
        if (effectiveAllowDomains.Count > 0)
        {
            sb.Append("--domains=").Append(string.Join(',', effectiveAllowDomains)).Append(' ');
        }

        if (profile.DenyDomains.Count > 0)
        {
            sb.Append("--exclude-domains=").Append(string.Join(',', profile.DenyDomains)).Append(' ');
        }

        sb.Append("--output-file=\"").Append(logPath).Append("\"");
        return sb.ToString();
    }

    private static IReadOnlyList<string> BuildEffectiveAllowDomains(IReadOnlyList<string> configuredAllowDomains, IReadOnlyList<string> urls)
    {
        var domains = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var domain in configuredAllowDomains)
        {
            var value = domain?.Trim();
            if (!string.IsNullOrWhiteSpace(value))
            {
                domains.Add(value);
            }
        }

        foreach (var url in urls)
        {
            if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
            {
                continue;
            }

            if (!string.IsNullOrWhiteSpace(uri.Host))
            {
                domains.Add(uri.Host.ToLowerInvariant());
            }
        }

        return domains.ToList();
    }

    private static bool LogContainsOptionError(string logPath, string option)
    {
        try
        {
            if (!File.Exists(logPath))
            {
                return false;
            }

            var text = File.ReadAllText(logPath);
            return text.Contains("unrecognized option", StringComparison.OrdinalIgnoreCase) &&
                   text.Contains(option, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }

    private static string BuildRipBatArgs(string urlListPath, string mirrorFolder, string logPath)
    {
        return $"\"{urlListPath}\" \"{mirrorFolder}\" \"{logPath}\"";
    }

    private static async Task<DownloadResult> RunProcessAsync(
        string fileName,
        string arguments,
        string workingDirectory,
        string logPath,
        Guid runId,
        string manifestPath,
        string mirrorFolder,
        string toolName,
        CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = workingDirectory
        };

        try
        {
            using var process = Process.Start(startInfo);
            if (process is null)
            {
                return new DownloadResult(runId, manifestPath, logPath, mirrorFolder, false, $"Failed to start {toolName} process.");
            }

            var stdOut = await process.StandardOutput.ReadToEndAsync(cancellationToken);
            var stdErr = await process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);

            string wgetLogContent = string.Empty;
            try
            {
                if (File.Exists(logPath))
                {
                    wgetLogContent = await File.ReadAllTextAsync(logPath, cancellationToken);
                }
            }
            catch
            {
                // Ignore diagnostic read failures.
            }

            var combinedLog = new StringBuilder();
            combinedLog.AppendLine($"{toolName} {arguments}");
            combinedLog.AppendLine($"exit_code={process.ExitCode}");
            if (!string.IsNullOrWhiteSpace(stdOut))
            {
                combinedLog.AppendLine("--- stdout ---");
                combinedLog.AppendLine(stdOut);
            }
            if (!string.IsNullOrWhiteSpace(stdErr))
            {
                combinedLog.AppendLine("--- stderr ---");
                combinedLog.AppendLine(stdErr);
            }
            if (!string.IsNullOrWhiteSpace(wgetLogContent))
            {
                combinedLog.AppendLine("--- wget-log ---");
                combinedLog.AppendLine(wgetLogContent);
            }

            await File.WriteAllTextAsync(logPath, combinedLog.ToString(), cancellationToken);

            var hasMirroredHtml = Directory.Exists(mirrorFolder) &&
                                  Directory.EnumerateFiles(mirrorFolder, "*.html", SearchOption.AllDirectories).Any();
            var success = process.ExitCode == 0 || hasMirroredHtml;
            var error = process.ExitCode == 0
                ? null
                : hasMirroredHtml
                    ? $"{toolName} exited with code {process.ExitCode} (partial success: mirrored HTML detected)"
                    : $"{toolName} exited with code {process.ExitCode}";
            return new DownloadResult(runId, manifestPath, logPath, mirrorFolder, success, error);
        }
        catch (Exception ex)
        {
            await File.AppendAllTextAsync(logPath, ex.ToString(), cancellationToken);
            return new DownloadResult(runId, manifestPath, logPath, mirrorFolder, false, ex.Message);
        }
    }
}
