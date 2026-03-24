using System.IO.Compression;
using System.Text.Json;
using App.Core.Contracts;

namespace App.Core.Services;

public sealed class ProjectPackageService
{
    public async Task<string> ExportAsync(ProjectDefinition project, string adaptersRoot, string outputZipPath, CancellationToken cancellationToken = default)
    {
        var tempRoot = Path.Combine(Path.GetTempPath(), "retrievalstudy-package", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        Directory.CreateDirectory(Path.Combine(tempRoot, "adapters"));

        var options = new JsonSerializerOptions { WriteIndented = true };
        await File.WriteAllTextAsync(Path.Combine(tempRoot, "project.json"), JsonSerializer.Serialize(project, options), cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(tempRoot, "queries.json"), JsonSerializer.Serialize(project.Queries, options), cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(tempRoot, "scoring-profile.json"), JsonSerializer.Serialize(project.SeoWeights, options), cancellationToken);

        if (Directory.Exists(adaptersRoot))
        {
            foreach (var system in project.Systems.Where(s => s.Enabled))
            {
                var adapterKey = system.AdapterKey;
                var source = Path.Combine(adaptersRoot, $"{adapterKey}.adapter.json");
                if (File.Exists(source))
                {
                    var destination = Path.Combine(tempRoot, "adapters", $"{adapterKey}.adapter.json");
                    File.Copy(source, destination, overwrite: true);
                }
            }
        }

        Directory.CreateDirectory(Path.GetDirectoryName(outputZipPath)!);
        if (File.Exists(outputZipPath))
        {
            File.Delete(outputZipPath);
        }

        ZipFile.CreateFromDirectory(tempRoot, outputZipPath);
        Directory.Delete(tempRoot, recursive: true);
        return outputZipPath;
    }

    public async Task<ProjectDefinition?> ImportAsync(string zipPath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(zipPath))
        {
            return null;
        }

        var tempRoot = Path.Combine(Path.GetTempPath(), "retrievalstudy-package-import", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempRoot);
        ZipFile.ExtractToDirectory(zipPath, tempRoot);

        var projectJsonPath = Path.Combine(tempRoot, "project.json");
        if (!File.Exists(projectJsonPath))
        {
            Directory.Delete(tempRoot, recursive: true);
            return null;
        }

        var json = await File.ReadAllTextAsync(projectJsonPath, cancellationToken);
        var project = JsonSerializer.Deserialize<ProjectDefinition>(json);
        Directory.Delete(tempRoot, recursive: true);
        return project;
    }

    public ProjectDefinition Merge(ProjectDefinition current, ProjectDefinition imported)
    {
        var mergedSystems = current.Systems
            .Concat(imported.Systems)
            .GroupBy(s => s.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToList();

        var mergedQueries = current.Queries
            .Concat(imported.Queries)
            .GroupBy(q => q.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.Last())
            .ToList();

        return current with
        {
            Description = imported.Description ?? current.Description,
            Repetitions = imported.Repetitions,
            SchedulingOrder = imported.SchedulingOrder,
            PauseAtLoginSteps = imported.PauseAtLoginSteps,
            PauseAtExtractionReview = imported.PauseAtExtractionReview,
            Systems = mergedSystems,
            Queries = mergedQueries,
            Download = imported.Download,
            SeoWeights = imported.SeoWeights,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };
    }
}
