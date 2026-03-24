namespace App.Adapters.Contracts;

public sealed record AdapterRegistryEntry(
    string AdapterKey,
    string AdapterId,
    string SystemId,
    string Version,
    string Path);
