namespace App.Core.Interfaces;

public interface IArtifactStore
{
    Task<string> SaveTextAsync(string relativePath, string content, CancellationToken cancellationToken = default);
    Task<string> SaveBytesAsync(string relativePath, byte[] content, CancellationToken cancellationToken = default);
    string ResolvePath(string relativePath);
    string ComputeHash(byte[] content);
}
