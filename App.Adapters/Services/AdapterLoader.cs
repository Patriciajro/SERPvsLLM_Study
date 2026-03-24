using System.Text.Json;
using App.Adapters.Contracts;

namespace App.Adapters.Services;

public sealed class AdapterLoader
{
    public async Task<SystemAdapterAsset> LoadAsync(string path, CancellationToken cancellationToken = default)
    {
        var content = await File.ReadAllTextAsync(path, cancellationToken);
        var asset = JsonSerializer.Deserialize<SystemAdapterAsset>(content,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        return asset ?? throw new InvalidOperationException($"Unable to parse adapter file: {path}");
    }
}
