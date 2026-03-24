using App.Core.Contracts;

namespace App.Core.Interfaces;

public interface IRunRepository
{
    Task SaveRunAsync(RunRecord run, CancellationToken cancellationToken = default);
    Task<RunRecord?> GetRunAsync(Guid runId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RunRecord>> ListRunsByProjectAsync(Guid projectId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RunSummaryRecord>> ListRunSummariesByProjectAsync(Guid projectId, CancellationToken cancellationToken = default);

    Task SaveRunJobAsync(RunJobRecord job, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RunJobRecord>> ListRunJobsAsync(Guid runId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<HistoricalRunJobStateRecord>> ListHistoricalRunJobStatesAsync(Guid runId, CancellationToken cancellationToken = default);

    Task AddStepEventAsync(RunStepEventRecord stepEvent, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RunStepEventRecord>> ListStepEventsAsync(Guid jobId, CancellationToken cancellationToken = default);

    Task SaveUrlObservationAsync(UrlObservation observation, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UrlObservation>> ListUrlObservationsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default);
    Task SaveRejectedUrlObservationAsync(RejectedUrlObservationRecord record, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<RejectedUrlObservationRecord>> ListRejectedUrlObservationsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default);

    Task SaveUrlFeatureAsync(UrlFeatureRecord feature, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UrlFeatureRecord>> ListUrlFeaturesAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default);

    Task SaveSeoAuditAsync(Guid runId, Guid jobId, SeoAuditResult result, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SeoAuditResult>> ListSeoAuditsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default);

    Task SaveBackfillAuditAsync(BackfillAuditRecord audit, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BackfillAuditRecord>> ListBackfillAuditsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default);
}
