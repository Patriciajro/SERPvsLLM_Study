using App.Adapters.Contracts;
using App.Adapters.Services;
using App.Core.Interfaces;

namespace App.Tests;

public sealed class AdapterExecutionEngineTests
{
    [Fact]
    public async Task ReadyCheckAsync_ReportsSelectorIssuesAndSummary()
    {
        var host = new FakeHost(result: "false");
        var engine = new AdapterExecutionEngine();
        var asset = new SystemAdapterAsset(
            "google-serp-v1",
            "google",
            "1.0.0",
            "https://www.google.com",
            [new AdapterStepContract("SearchInput", "type", "textarea[name='q']", false, false)],
            new AdapterExtractionContract("#search", "#search a[href]", "#pnnext", 20),
            new Dictionary<string, string>());

        var diagnostics = await engine.ReadyCheckAsync(host, asset);

        Assert.NotEmpty(diagnostics);
        Assert.Contains(diagnostics, d => d.Contains("selector not found", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(diagnostics, d => d.Contains("Ready-check completed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task ReadyCheckAsync_ReportsScriptExecutionErrors()
    {
        var host = new FakeHost(throwOnExecute: true);
        var engine = new AdapterExecutionEngine();
        var asset = new SystemAdapterAsset(
            "google-serp-v1",
            "google",
            "1.0.0",
            "https://www.google.com",
            [new AdapterStepContract("SearchInput", "type", "textarea[name='q']", false, false)],
            new AdapterExtractionContract("#search", "#search a[href]", "#pnnext", 20),
            new Dictionary<string, string>());

        var diagnostics = await engine.ReadyCheckAsync(host, asset);

        Assert.Contains(diagnostics, d => d.Contains("script execution error", StringComparison.OrdinalIgnoreCase));
    }

    private sealed class FakeHost : IWebTabHost
    {
        private readonly string _result;
        private readonly bool _throwOnExecute;

        public FakeHost(string result = "true", bool throwOnExecute = false)
        {
            _result = result;
            _throwOnExecute = throwOnExecute;
        }

        public string SystemId => "fake";

        public Task NavigateAsync(string url, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<string> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default)
        {
            if (_throwOnExecute)
            {
                throw new InvalidOperationException("script failed");
            }

            return Task.FromResult(_result);
        }

        public Task<string> CaptureHtmlAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult("<html />");
        }

        public Task<byte[]> CaptureScreenshotAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Array.Empty<byte>());
        }
    }
}
