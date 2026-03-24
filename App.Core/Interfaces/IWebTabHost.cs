namespace App.Core.Interfaces;

public interface IWebTabHost
{
    string SystemId { get; }
    Task NavigateAsync(string url, CancellationToken cancellationToken = default);
    Task<string> ExecuteScriptAsync(string script, CancellationToken cancellationToken = default);
    Task<string> CaptureHtmlAsync(CancellationToken cancellationToken = default);
    Task<byte[]> CaptureScreenshotAsync(CancellationToken cancellationToken = default);
}
