using App.Core.Interfaces;

namespace App.UI.Services;

public sealed class MauiWebTabHost : IWebTabHost
{
    private readonly WebView _webView;
    private readonly object _navigationSync = new();
    private volatile bool _navigationInFlight;

    public MauiWebTabHost(string systemId, WebView webView)
    {
        SystemId = systemId;
        _webView = webView;
    }

    public string SystemId { get; }

    public async Task NavigateAsync(string url, CancellationToken cancellationToken = default)
    {
        TaskCompletionSource<bool>? tcs = null;
        EventHandler<WebNavigatedEventArgs>? handler = null;
        lock (_navigationSync)
        {
            _navigationInFlight = true;
            tcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            handler = (_, args) =>
            {
                if (args.Result != WebNavigationResult.Success)
                {
                    tcs.TrySetResult(false);
                    return;
                }

                tcs.TrySetResult(true);
            };
            _webView.Navigated += handler;
        }

        _webView.Source = url;

        try
        {
            var completed = await Task.WhenAny(tcs!.Task, Task.Delay(TimeSpan.FromSeconds(20), cancellationToken));
            if (completed != tcs.Task)
            {
                // Last resort pause if WebView did not raise a navigated event in time.
                await Task.Delay(1200, cancellationToken);
            }
            else
            {
                await tcs.Task;
                await Task.Delay(400, cancellationToken);
            }
        }
        finally
        {
            if (handler is not null)
            {
                _webView.Navigated -= handler;
            }

            _navigationInFlight = false;
        }
    }

    public async Task<string> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default)
    {
        // Give the page a moment to finish navigation before querying DOM.
        for (var i = 0; i < 25 && _navigationInFlight; i++)
        {
            await Task.Delay(120, cancellationToken);
        }

        for (var attempt = 1; attempt <= 6; attempt++)
        {
            try
            {
                var result = await _webView.EvaluateJavaScriptAsync(script);
                if (!IsNullJsResult(result))
                {
                    return result;
                }
            }
            catch
            {
                // Swallow and retry. Caller receives empty result after retries.
            }

            await Task.Delay(180 * attempt, cancellationToken);
        }

        return string.Empty;
    }

    public async Task<string> CaptureHtmlAsync(CancellationToken cancellationToken = default)
    {
        return await ExecuteScriptAsync("document.documentElement.outerHTML");
    }

    public Task<byte[]> CaptureScreenshotAsync(CancellationToken cancellationToken = default)
    {
        // MAUI WebView does not expose a cross-platform screenshot API.
        return Task.FromResult(Array.Empty<byte>());
    }

    private static bool IsNullJsResult(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        var trimmed = value.Trim();
        return string.Equals(trimmed, "null", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(trimmed, "undefined", StringComparison.OrdinalIgnoreCase);
    }
}
