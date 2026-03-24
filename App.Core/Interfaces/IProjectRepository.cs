using App.Core.Contracts;

namespace App.Core.Interfaces;

public interface IProjectRepository
{
    Task SaveProjectAsync(ProjectDefinition project, CancellationToken cancellationToken = default);
    Task<ProjectDefinition?> GetProjectAsync(Guid projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProjectDefinition>> ListProjectsAsync(CancellationToken cancellationToken = default);
}
