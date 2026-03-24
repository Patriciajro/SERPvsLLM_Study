namespace App.Diagnostics.Services;

public interface IDiagnosticSink
{
    Task WriteAsync(string category, string message, CancellationToken cancellationToken = default);
}
