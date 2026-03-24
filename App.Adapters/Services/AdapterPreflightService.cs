using App.Core.Contracts;
using App.Core.Interfaces;

namespace App.Adapters.Services;

public sealed class AdapterPreflightService
{
    private readonly ProjectAdapterResolver _resolver;
    private readonly AdapterSchemaValidator _validator;
    private readonly AdapterExecutionEngine _executionEngine;

    public AdapterPreflightService(
        ProjectAdapterResolver resolver,
        AdapterSchemaValidator validator,
        AdapterExecutionEngine executionEngine)
    {
        _resolver = resolver;
        _validator = validator;
        _executionEngine = executionEngine;
    }

    public async Task<IReadOnlyList<PreflightCheckResult>> ValidateEnabledSystemsAsync(
        ProjectDefinition project,
        string adaptersRoot,
        Func<string, IWebTabHost?> hostResolver,
        bool includeReadyCheck,
        CancellationToken cancellationToken = default)
    {
        var results = new List<PreflightCheckResult>();

        foreach (var system in project.Systems.Where(s => s.Enabled))
        {
            var asset = await _resolver.ResolveForSystemAsync(adaptersRoot, system, cancellationToken);
            if (asset is null)
            {
                results.Add(new PreflightCheckResult(
                    $"adapter_resolve_{system.Id}",
                    false,
                    PreflightSeverity.Error,
                    $"Adapter not found for system '{system.Id}' (key='{system.AdapterKey}', version='{system.AdapterVersion ?? "latest"}')."));
                continue;
            }

            var schemaErrors = _validator.Validate(asset);
            if (schemaErrors.Count > 0)
            {
                foreach (var error in schemaErrors)
                {
                    results.Add(new PreflightCheckResult(
                        $"adapter_schema_{system.Id}",
                        false,
                        PreflightSeverity.Error,
                        $"Schema validation error for '{system.Id}': {error}"));
                }

                continue;
            }

            results.Add(new PreflightCheckResult(
                $"adapter_schema_{system.Id}",
                true,
                PreflightSeverity.Info,
                $"Adapter schema valid for '{system.Id}' ({asset.AdapterId} v{asset.Version})."));

            if (!includeReadyCheck)
            {
                continue;
            }

            var host = hostResolver(system.Id);
            if (host is null)
            {
                results.Add(new PreflightCheckResult(
                    $"adapter_ready_{system.Id}",
                    false,
                    PreflightSeverity.Warning,
                    $"Ready-check host unavailable for '{system.Id}'."));
                continue;
            }

            var diagnostics = await _executionEngine.ReadyCheckAsync(host, asset, cancellationToken);
            var failures = diagnostics.Where(d =>
                d.Contains("selector not found", StringComparison.OrdinalIgnoreCase) ||
                d.Contains("script execution error", StringComparison.OrdinalIgnoreCase)).ToList();

            if (failures.Count == 0)
            {
                results.Add(new PreflightCheckResult(
                    $"adapter_ready_{system.Id}",
                    true,
                    PreflightSeverity.Info,
                    $"Ready-check passed for '{system.Id}'."));
            }
            else
            {
                results.Add(new PreflightCheckResult(
                    $"adapter_ready_{system.Id}",
                    false,
                    PreflightSeverity.Warning,
                    $"Ready-check reported {failures.Count} issue(s) for '{system.Id}'."));
            }
        }

        return results;
    }
}
