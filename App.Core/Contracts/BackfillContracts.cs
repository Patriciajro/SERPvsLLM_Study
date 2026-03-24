namespace App.Core.Contracts;

public sealed record BackfillJobResult(
    Guid JobId,
    bool Success,
    int UrlCount,
    int SeoPages,
    string Message,
    int ObservedUrls = 0,
    int FeatureRowsCreated = 0,
    int MissingMirrorCount = 0,
    int AnalyzerFailureCount = 0,
    double FeatureCoverageRatio = 0);

public sealed record BackfillResult(
    Guid RunId,
    int TotalJobs,
    int SuccessfulJobs,
    int FailedJobs,
    IReadOnlyList<BackfillJobResult> Jobs);

public sealed record BackfillAuditRecord(
    Guid Id,
    Guid RunId,
    Guid JobId,
    string Mode,
    DateTimeOffset AtUtc,
    bool Success,
    string Message);
