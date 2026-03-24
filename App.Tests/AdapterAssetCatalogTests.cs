using App.Adapters.Services;
using App.Core.Interfaces;

namespace App.Tests;

public sealed class AdapterAssetCatalogTests
{
    [Theory]
    [InlineData("google-serp.adapter.json")]
    [InlineData("bing-serp.adapter.json")]
    [InlineData("yahoo-serp.adapter.json")]
    [InlineData("duckduckgo-serp.adapter.json")]
    [InlineData("chatgpt-web.adapter.json")]
    [InlineData("gemini-web.adapter.json")]
    [InlineData("claude-web.adapter.json")]
    [InlineData("grok-web.adapter.json")]
    [InlineData("meta-ai-web.adapter.json")]
    public async Task AdapterAsset_LoadsAndValidates(string fileName)
    {
        var assetPath = ResolveAdapterPath(fileName);
        Assert.True(File.Exists(assetPath), $"Adapter asset not found: {assetPath}");

        var loader = new AdapterLoader();
        var asset = await loader.LoadAsync(assetPath);
        var validator = new AdapterSchemaValidator();
        var errors = validator.Validate(asset);

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData("google-serp.adapter.json")]
    [InlineData("bing-serp.adapter.json")]
    [InlineData("yahoo-serp.adapter.json")]
    [InlineData("duckduckgo-serp.adapter.json")]
    [InlineData("chatgpt-web.adapter.json")]
    [InlineData("gemini-web.adapter.json")]
    [InlineData("claude-web.adapter.json")]
    [InlineData("grok-web.adapter.json")]
    [InlineData("meta-ai-web.adapter.json")]
    public async Task AdapterAsset_ReadyCheckBaseline_DoesNotReportExecutionErrors(string fileName)
    {
        var assetPath = ResolveAdapterPath(fileName);
        var loader = new AdapterLoader();
        var asset = await loader.LoadAsync(assetPath);
        var engine = new AdapterExecutionEngine();

        var diagnostics = await engine.ReadyCheckAsync(new ReadyHost(), asset);

        Assert.DoesNotContain(diagnostics, d => d.Contains("script execution error", StringComparison.OrdinalIgnoreCase));
    }

    private static string ResolveAdapterPath(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "RetrievalStudy.slnx")))
        {
            dir = dir.Parent;
        }

        Assert.NotNull(dir);
        return Path.Combine(dir!.FullName, "App.UI", "Resources", "Raw", "Adapters", fileName);
    }

    private sealed class ReadyHost : IWebTabHost
    {
        public string SystemId => "ready";

        public Task NavigateAsync(string url, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<string> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default)
        {
            return Task.FromResult("true");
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
