using App.Adapters.Contracts;
using App.Core.Contracts;

namespace App.Adapters.Services;

public sealed class ProjectAdapterResolver
{
    private readonly AdapterRegistry _registry;
    private readonly AdapterLoader _loader;

    public ProjectAdapterResolver(AdapterRegistry registry, AdapterLoader loader)
    {
        _registry = registry;
        _loader = loader;
    }

    public async Task<SystemAdapterAsset?> ResolveForSystemAsync(
        string adaptersRoot,
        StudySystem system,
        CancellationToken cancellationToken = default)
    {
        var path = await _registry.ResolvePathAsync(
            adaptersRoot,
            system.AdapterKey,
            system.AdapterVersion,
            system.AdapterOverridePath,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(path))
        {
            return null;
        }

        return await _loader.LoadAsync(path, cancellationToken);
    }
}
