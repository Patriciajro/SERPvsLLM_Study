using App.Adapters.Contracts;
using App.Adapters.Services;
using App.Core.Interfaces;

namespace App.Tests;

public sealed class AdapterStepRunnerTests
{
    [Fact]
    public async Task ExecuteAsync_TypeAction_UsesWebHostScriptExecution()
    {
        var host = new FakeWebTabHost();
        var runner = new AdapterStepRunner();
        var step = new AdapterStepContract("TypePrompt", "type", "textarea[name='q']", false, false);

        await runner.ExecuteAsync(host, step, "best headphones");

        Assert.NotNull(host.LastScript);
        Assert.Contains("textarea[name=\\'q\\']", host.LastScript, StringComparison.Ordinal);
        Assert.Contains("best headphones", host.LastScript, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_ClickAction_UsesWebHostScriptExecution()
    {
        var host = new FakeWebTabHost();
        var runner = new AdapterStepRunner();
        var step = new AdapterStepContract("Submit", "click", "button[type='submit']", false, false);

        await runner.ExecuteAsync(host, step, "unused");

        Assert.NotNull(host.LastScript);
        Assert.Contains(".click()", host.LastScript, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ExecuteAsync_UnsupportedAction_ReturnsMarker()
    {
        var host = new FakeWebTabHost();
        var runner = new AdapterStepRunner();
        var step = new AdapterStepContract("Wait", "wait", "#x", false, false);

        var result = await runner.ExecuteAsync(host, step, "unused");

        Assert.Equal("unsupported-action:wait", result);
    }

    private sealed class FakeWebTabHost : IWebTabHost
    {
        public string SystemId => "fake";
        public string? LastScript { get; private set; }

        public Task NavigateAsync(string url, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task<string> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default)
        {
            LastScript = script;
            return Task.FromResult("ok");
        }

        public Task<string> CaptureHtmlAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult("<html></html>");
        }

        public Task<byte[]> CaptureScreenshotAsync(CancellationToken cancellationToken = default)
        {
            return Task.FromResult(Array.Empty<byte>());
        }
    }
}
