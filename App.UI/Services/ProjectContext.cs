using App.Core.Contracts;

namespace App.UI.Services;

public interface IProjectContext
{
    ProjectDefinition? CurrentProject { get; set; }
    IReadOnlySet<Guid> PinnedProjectIds { get; }
    IReadOnlyDictionary<Guid, DateTimeOffset> LastOpenedAtUtc { get; }
    void MarkOpened(Guid projectId);
    void TogglePinned(Guid projectId);
    bool IsPinned(Guid projectId);
}

public sealed class ProjectContext : IProjectContext
{
    public ProjectDefinition? CurrentProject { get; set; }
    private readonly HashSet<Guid> _pinnedProjectIds = [];
    private readonly Dictionary<Guid, DateTimeOffset> _lastOpenedAtUtc = [];

    public IReadOnlySet<Guid> PinnedProjectIds => _pinnedProjectIds;
    public IReadOnlyDictionary<Guid, DateTimeOffset> LastOpenedAtUtc => _lastOpenedAtUtc;

    public void MarkOpened(Guid projectId)
    {
        _lastOpenedAtUtc[projectId] = DateTimeOffset.UtcNow;
    }

    public void TogglePinned(Guid projectId)
    {
        if (!_pinnedProjectIds.Add(projectId))
        {
            _pinnedProjectIds.Remove(projectId);
        }
    }

    public bool IsPinned(Guid projectId)
    {
        return _pinnedProjectIds.Contains(projectId);
    }
}
