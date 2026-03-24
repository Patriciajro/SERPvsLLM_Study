using App.Adapters.Contracts;
using App.Core.Interfaces;
using System.Diagnostics;

namespace App.Adapters.Services;

public sealed class AdapterExecutionEngine
{
    public async Task<IReadOnlyList<string>> ReadyCheckAsync(IWebTabHost host, SystemAdapterAsset asset, CancellationToken cancellationToken = default)
    {
        var diagnostics = new List<string>();
        var runTimer = Stopwatch.StartNew();

        await host.NavigateAsync(asset.StartUrl, cancellationToken);

        for (var i = 0; i < asset.Steps.Count; i++)
        {
            var step = asset.Steps[i];
            var stepTimer = Stopwatch.StartNew();
            try
            {
                var probe = $"(() => !!document.querySelector('{Escape(step.Selector)}'))();";
                var result = await host.ExecuteScriptAsync(probe, cancellationToken);
                stepTimer.Stop();

                if (!result.Contains("true", StringComparison.OrdinalIgnoreCase))
                {
                    diagnostics.Add($"[{i}] {step.Name}/{step.Action}: selector not found ({step.Selector}) in {stepTimer.ElapsedMilliseconds}ms");
                }
            }
            catch (Exception ex)
            {
                stepTimer.Stop();
                diagnostics.Add($"[{i}] {step.Name}/{step.Action}: script execution error after {stepTimer.ElapsedMilliseconds}ms - {ex.Message}");
            }
        }

        runTimer.Stop();
        diagnostics.Add($"Ready-check completed in {runTimer.ElapsedMilliseconds}ms for system '{asset.SystemId}' with {diagnostics.Count(d => d.Contains(':'))} issue(s).");

        return diagnostics;
    }

    public string BuildExtractionScript(SystemAdapterAsset asset)
    {
        asset.Scripts.TryGetValue("extractor", out var script);
        if (!string.IsNullOrWhiteSpace(script))
        {
            return script;
        }

        return
            "(() => {" +
            $" const links = [...document.querySelectorAll('{Escape(asset.Extraction.LinkSelector)}')]" +
            ".map(a => a.href).filter(Boolean);" +
            " return JSON.stringify({ links });" +
            " })();";
    }

    private static string Escape(string value) => value.Replace("'", "\\'");
}
