using App.Adapters.Contracts;

namespace App.Adapters.Services;

public sealed class AdapterRegistry
{
    private readonly AdapterLoader _loader;

    public AdapterRegistry(AdapterLoader loader)
    {
        _loader = loader;
    }

    public async Task<IReadOnlyList<AdapterRegistryEntry>> ScanAsync(string adaptersRoot, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(adaptersRoot))
        {
            return [];
        }

        var files = Directory.GetFiles(adaptersRoot, "*.adapter.json", SearchOption.TopDirectoryOnly);
        var entries = new List<AdapterRegistryEntry>();

        foreach (var file in files)
        {
            var asset = await _loader.LoadAsync(file, cancellationToken);
            var adapterKey = ExtractKey(file, asset.AdapterId, asset.SystemId);
            entries.Add(new AdapterRegistryEntry(adapterKey, asset.AdapterId, asset.SystemId, asset.Version, file));
        }

        return entries
            .OrderBy(e => e.AdapterKey, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(e => e.Version, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public async Task<string?> ResolvePathAsync(
        string adaptersRoot,
        string adapterKey,
        string? version,
        string? overridePath,
        CancellationToken cancellationToken = default)
    {
        if (!string.IsNullOrWhiteSpace(overridePath) && File.Exists(overridePath))
        {
            return overridePath;
        }

        var entries = await ScanAsync(adaptersRoot, cancellationToken);
        var matching = entries.Where(e => string.Equals(e.AdapterKey, adapterKey, StringComparison.OrdinalIgnoreCase));
        if (!string.IsNullOrWhiteSpace(version))
        {
            matching = matching.Where(e => string.Equals(e.Version, version, StringComparison.OrdinalIgnoreCase));
        }

        return matching
            .OrderByDescending(e => e.Version, StringComparer.OrdinalIgnoreCase)
            .Select(e => e.Path)
            .FirstOrDefault();
    }

    private static string ExtractKey(string filePath, string adapterId, string systemId)
    {
        var fileName = Path.GetFileName(filePath);
        if (!string.IsNullOrWhiteSpace(fileName) && fileName.EndsWith(".adapter.json", StringComparison.OrdinalIgnoreCase))
        {
            return fileName[..^".adapter.json".Length];
        }

        if (!string.IsNullOrWhiteSpace(adapterId))
        {
            var idx = adapterId.LastIndexOf("-v", StringComparison.OrdinalIgnoreCase);
            return idx > 0 ? adapterId[..idx] : adapterId;
        }

        return systemId;
    }
}
