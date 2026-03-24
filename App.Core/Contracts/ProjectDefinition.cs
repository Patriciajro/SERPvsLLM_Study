namespace App.Core.Contracts;

public sealed record DownloadProfile(
    string Name,
    string? WgetPath,
    IReadOnlyList<string> AllowDomains,
    IReadOnlyList<string> DenyDomains,
    int RateLimitKbps,
    int RetryCount,
    int MaxDownloadMegabytes,
    string HashStrategy,
    string? RipBatPath = null,
    bool UseRipBatPrimary = false);

public sealed record SeoWeights(
    double TitleWeight,
    double MetaDescriptionWeight,
    double H1Weight,
    double CanonicalWeight,
    double CrawlabilityWeight,
    double LanguageWeight);

public sealed record ProjectDefinition(
    Guid Id,
    string Name,
    string Slug,
    string? Description,
    string RootFolder,
    string DefaultLocale,
    string TimeZone,
    int Repetitions,
    string SchedulingOrder,
    bool PauseAtLoginSteps,
    bool PauseAtExtractionReview,
    IReadOnlyList<StudySystem> Systems,
    IReadOnlyList<QuerySpec> Queries,
    DownloadProfile Download,
    SeoWeights SeoWeights,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc);
