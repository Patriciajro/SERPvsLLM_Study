namespace App.Adapters.Services;

public sealed class AdapterAssetPathService
{
    public string? ResolveAdaptersRoot()
    {
        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "Adapters"),
            Path.Combine(AppContext.BaseDirectory, "Resources", "Raw", "Adapters")
        };

        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            candidates.Add(Path.Combine(current.FullName, "App.UI", "Resources", "Raw", "Adapters"));
            current = current.Parent;
        }

        return candidates.FirstOrDefault(Directory.Exists);
    }
}
