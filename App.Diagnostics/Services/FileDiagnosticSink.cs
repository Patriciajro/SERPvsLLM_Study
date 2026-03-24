namespace App.Diagnostics.Services;

public sealed class FileDiagnosticSink : IDiagnosticSink
{
    private readonly string _root;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public FileDiagnosticSink(string root)
    {
        _root = root;
        Directory.CreateDirectory(_root);
    }

    public Task WriteAsync(string category, string message, CancellationToken cancellationToken = default)
    {
        return WriteInternalAsync(category, message, cancellationToken);
    }

    private async Task WriteInternalAsync(string category, string message, CancellationToken cancellationToken)
    {
        var file = Path.Combine(_root, $"{DateTime.UtcNow:yyyyMMdd}.log");
        var line = $"{DateTime.UtcNow:O}\t{category}\t{message}{Environment.NewLine}";

        await _writeLock.WaitAsync(cancellationToken);
        try
        {
            // Keep writes serialized and allow readers to tail logs while app is running.
            await using var stream = new FileStream(
                file,
                FileMode.Append,
                FileAccess.Write,
                FileShare.ReadWrite,
                bufferSize: 4096,
                options: FileOptions.Asynchronous);
            await using var writer = new StreamWriter(stream);
            await writer.WriteAsync(line.AsMemory(), cancellationToken);
            await writer.FlushAsync(cancellationToken);
        }
        finally
        {
            _writeLock.Release();
        }
    }
}
