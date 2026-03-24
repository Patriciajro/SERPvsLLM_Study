using System.Text.Json;
using App.Core.Contracts;
using App.Core.Interfaces;
using App.Core.Services;
using App.Diagnostics.Services;
using App.SeoAudit.Services;

namespace App.Downloader.Services;

public sealed class RunBackfillService
{
    private readonly IRunRepository _runRepository;
    private readonly IArtifactStore _artifactStore;
    private readonly LinkExtractionService _linkExtractionService;
    private readonly StudyUrlFilterService _studyUrlFilterService;
    private readonly WgetDownloadService _wgetDownloadService;
    private readonly OfflineSeoAnalyzer _offlineSeoAnalyzer;
    private readonly IDiagnosticSink _diagnosticSink;

    public RunBackfillService(
        IRunRepository runRepository,
        IArtifactStore artifactStore,
        LinkExtractionService linkExtractionService,
        StudyUrlFilterService studyUrlFilterService,
        WgetDownloadService wgetDownloadService,
        OfflineSeoAnalyzer offlineSeoAnalyzer,
        IDiagnosticSink diagnosticSink)
    {
        _runRepository = runRepository;
        _artifactStore = artifactStore;
        _linkExtractionService = linkExtractionService;
        _studyUrlFilterService = studyUrlFilterService;
        _wgetDownloadService = wgetDownloadService;
        _offlineSeoAnalyzer = offlineSeoAnalyzer;
        _diagnosticSink = diagnosticSink;
    }

    public async Task<BackfillResult> BackfillFromSavedLinksAsync(
        Guid runId,
        IEnumerable<Guid>? jobIds = null,
        CancellationToken cancellationToken = default)
    {
        var run = await _runRepository.GetRunAsync(runId, cancellationToken)
                  ?? throw new InvalidOperationException($"Run not found: {runId}");
        var project = await LoadProjectSnapshotAsync(run.ConfigSnapshotPath, cancellationToken);
        var allJobs = await _runRepository.ListRunJobsAsync(runId, cancellationToken);
        var requested = jobIds?.ToHashSet() ?? [];
        var selectedJobs = requested.Count == 0
            ? allJobs
            : allJobs.Where(j => requested.Contains(j.Id)).ToList();

        var results = new List<BackfillJobResult>();
        foreach (var job in selectedJobs)
        {
            cancellationToken.ThrowIfCancellationRequested();
            results.Add(await BackfillJobFromSavedLinksAsync(run, project, job, cancellationToken));
        }

        return new BackfillResult(
            runId,
            results.Count,
            results.Count(r => r.Success),
            results.Count(r => !r.Success),
            results);
    }

    public Task<BackfillResult> BackfillFullReplayAsync(
        Guid runId,
        IEnumerable<Guid>? jobIds = null,
        CancellationToken cancellationToken = default)
    {
        var jobs = jobIds?.Distinct().ToList() ?? [];
        var results = jobs.Count == 0
            ? Array.Empty<BackfillJobResult>()
            : jobs.Select(jobId => new BackfillJobResult(jobId, false, 0, 0, "Full replay backfill is not implemented in this build."))
                .ToArray();

        return Task.FromResult(new BackfillResult(
            runId,
            results.Length,
            0,
            results.Length,
            results));
    }

    private async Task<BackfillJobResult> BackfillJobFromSavedLinksAsync(
        RunRecord run,
        ProjectDefinition project,
        RunJobRecord job,
        CancellationToken cancellationToken)
    {
        var stepName = "HistoricalBackfill";
        var stepSequence = Math.Max(job.CurrentStepIndex, 1);

        try
        {
            await _runRepository.AddStepEventAsync(new RunStepEventRecord(
                Guid.NewGuid(),
                job.Id,
                stepName,
                stepSequence,
                "BackfillStarted",
                DateTimeOffset.UtcNow,
                "saved-links"), cancellationToken);

            var extractionFiles = ResolveExtractionArtifactFiles(run.ConfigSnapshotPath, job.Id);
            var extracted = new List<string>();
            foreach (var file in extractionFiles)
            {
                var raw = await TryReadExtractionRawAsync(file, cancellationToken);
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                extracted.AddRange(ExtractionResultLinkParser.ParseExtractedLinks(raw));
            }

            var candidates = extracted.Select((url, index) =>
                new CandidateExtractedUrl(
                    url,
                    GuessSystemClass(job.SystemId) == "SERP" ? "serp-result" : "response-body",
                    index,
                    null,
                    job.SystemId)).ToList();
            var accepted = _studyUrlFilterService.FilterAcceptedUrls(candidates, job.SystemId);
            var rejected = _studyUrlFilterService.FilterRejectedUrls(candidates, job.SystemId);
            var normalized = _linkExtractionService.DistinctHttpLinks(accepted.Select(url =>
                new ExtractionLink(url.CanonicalUrl, job.SystemId, job.QueryId, job.Lang)));
            var observations = normalized
                .Select((url, index) =>
                {
                    var normalizedUrl = ExtractionResultLinkParser.NormalizeForStudy(url, job.SystemId)!;
                    return new UrlObservation(
                        Guid.NewGuid(),
                        run.Id,
                        job.Id,
                        job.SystemId,
                        GuessSystemClass(job.SystemId),
                        job.QueryId,
                        job.Lang,
                        url,
                        normalizedUrl.CanonicalUrl,
                        normalizedUrl.Domain,
                        index + 1,
                        GuessSystemClass(job.SystemId) == "SERP" ? 1 + (index / 10) : null,
                        GuessSystemClass(job.SystemId) == "SERP" ? 1 + (index % 10) : null,
                        index < 20,
                        "saved-links-backfill",
                        DateTimeOffset.UtcNow);
                })
                .ToList();
            foreach (var rejectedUrl in rejected)
            {
                await _runRepository.SaveRejectedUrlObservationAsync(new RejectedUrlObservationRecord(
                    Guid.NewGuid(),
                    run.Id,
                    job.Id,
                    job.SystemId,
                    job.QueryId,
                    job.Lang,
                    rejectedUrl.RawUrl,
                    rejectedUrl.CanonicalUrl,
                    rejectedUrl.Domain,
                    rejectedUrl.RejectionCategory,
                    rejectedUrl.RejectionReason,
                    rejectedUrl.SourceContext,
                    DateTimeOffset.UtcNow), cancellationToken);
            }

            if (normalized.Count == 0)
            {
                const string noLinks = "No reusable extracted links were found for this historical job.";
                await _runRepository.AddStepEventAsync(new RunStepEventRecord(
                    Guid.NewGuid(),
                    job.Id,
                    stepName,
                    stepSequence,
                    "BackfillFailed",
                    DateTimeOffset.UtcNow,
                    noLinks), cancellationToken);
                await _runRepository.SaveBackfillAuditAsync(new BackfillAuditRecord(
                    Guid.NewGuid(),
                    run.Id,
                    job.Id,
                    "saved-links",
                    DateTimeOffset.UtcNow,
                    false,
                    noLinks), cancellationToken);
                return new BackfillJobResult(job.Id, false, 0, 0, noLinks, 0, 0, 0, 0, 0);
            }

            foreach (var observation in observations)
            {
                await _runRepository.SaveUrlObservationAsync(observation, cancellationToken);
            }

            var downloadsRelative = BuildBackfillDownloadsRelativePath(run.ConfigSnapshotPath, job.Id);
            var downloadsRoot = _artifactStore.ResolvePath(downloadsRelative);
            var downloadRequest = new DownloadRequest(run.Id, normalized.ToList(), project.Download, downloadsRoot);
            var downloadResult = await _wgetDownloadService.RunAsync(downloadRequest, cancellationToken);

            await SaveJsonArtifactAsync(
                run.ConfigSnapshotPath,
                job.Id,
                $"backfill-download-result-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}",
                JsonSerializer.Serialize(downloadResult),
                cancellationToken);

            IReadOnlyList<SeoAuditResult> seoResults = [];
            IReadOnlyList<UrlFeatureRecord> featureRecords = [];
            var missingMirrorCount = 0;
            var analyzerFailureCount = 0;
            if (downloadResult.Success && Directory.Exists(downloadResult.MirrorFolder))
            {
                var analysis = await AnalyzeObservedUrlsAsync(downloadResult.MirrorFolder, normalized, project.SeoWeights, run.Id, job.Id, project.Queries.FirstOrDefault(q => q.Id == job.QueryId)?.BaseQuery, cancellationToken);
                seoResults = analysis.SeoResults;
                featureRecords = analysis.FeatureRecords;
                missingMirrorCount = analysis.MissingMirrorCount;
                analyzerFailureCount = analysis.AnalyzerFailureCount;
                foreach (var seo in seoResults)
                {
                    await _runRepository.SaveSeoAuditAsync(run.Id, job.Id, seo, cancellationToken);
                }
                foreach (var feature in featureRecords)
                {
                    await _runRepository.SaveUrlFeatureAsync(feature, cancellationToken);
                }

                await SaveJsonArtifactAsync(
                    run.ConfigSnapshotPath,
                    job.Id,
                    $"backfill-seo-results-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}",
                    JsonSerializer.Serialize(seoResults),
                    cancellationToken);
                await SaveJsonArtifactAsync(
                    run.ConfigSnapshotPath,
                    job.Id,
                    $"backfill-url-features-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}",
                    JsonSerializer.Serialize(featureRecords),
                    cancellationToken);
            }

            var message = downloadResult.Success
                ? $"Saved-links backfill completed. urls={normalized.Count}; seoPages={seoResults.Count}."
                : $"Saved-links backfill download failed: {downloadResult.Error ?? "unknown error"}";

            await _runRepository.AddStepEventAsync(new RunStepEventRecord(
                Guid.NewGuid(),
                job.Id,
                stepName,
                stepSequence,
                downloadResult.Success ? "BackfillCompleted" : "BackfillFailed",
                DateTimeOffset.UtcNow,
                message), cancellationToken);
            await _runRepository.SaveBackfillAuditAsync(new BackfillAuditRecord(
                Guid.NewGuid(),
                run.Id,
                job.Id,
                "saved-links",
                DateTimeOffset.UtcNow,
                downloadResult.Success,
                message), cancellationToken);

            await _diagnosticSink.WriteAsync("run-backfill", $"run={run.Id:N}; job={job.Id:N}; success={downloadResult.Success}; {message}", cancellationToken);
            var coverage = normalized.Count == 0 ? 0d : (double)featureRecords.Count / normalized.Count;
            return new BackfillJobResult(job.Id, downloadResult.Success, normalized.Count, seoResults.Count, message, normalized.Count, featureRecords.Count, missingMirrorCount, analyzerFailureCount, coverage);
        }
        catch (Exception ex)
        {
            var message = $"Saved-links backfill failed: {ex.Message}";
            await _runRepository.AddStepEventAsync(new RunStepEventRecord(
                Guid.NewGuid(),
                job.Id,
                stepName,
                stepSequence,
                "BackfillFailed",
                DateTimeOffset.UtcNow,
                message), cancellationToken);
            await _runRepository.SaveBackfillAuditAsync(new BackfillAuditRecord(
                Guid.NewGuid(),
                run.Id,
                job.Id,
                "saved-links",
                DateTimeOffset.UtcNow,
                false,
                message), cancellationToken);
            await _diagnosticSink.WriteAsync("run-backfill-error", $"run={run.Id:N}; job={job.Id:N}; {ex}", cancellationToken);
            return new BackfillJobResult(job.Id, false, 0, 0, message, 0, 0, 0, 1, 0);
        }
    }

    private async Task<ProjectDefinition> LoadProjectSnapshotAsync(string configSnapshotPath, CancellationToken cancellationToken)
    {
        var fullPath = _artifactStore.ResolvePath(configSnapshotPath);
        var json = await File.ReadAllTextAsync(fullPath, cancellationToken);
        return JsonSerializer.Deserialize<ProjectDefinition>(json)
               ?? throw new InvalidOperationException($"Unable to parse run config snapshot: {configSnapshotPath}");
    }

    private IEnumerable<string> ResolveExtractionArtifactFiles(string configSnapshotPath, Guid jobId)
    {
        var runRoot = Path.GetDirectoryName(Path.GetDirectoryName(configSnapshotPath))
                      ?? throw new InvalidOperationException($"Invalid run config snapshot path: {configSnapshotPath}");
        var jsonDir = _artifactStore.ResolvePath(Path.Combine(runRoot, "jobs", jobId.ToString("N"), "json"));
        if (!Directory.Exists(jsonDir))
        {
            return [];
        }

        return Directory
            .GetFiles(jsonDir, "extraction-raw-page-*.json", SearchOption.TopDirectoryOnly)
            .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static async Task<string?> TryReadExtractionRawAsync(string path, CancellationToken cancellationToken)
    {
        var json = await File.ReadAllTextAsync(path, cancellationToken);
        using var doc = JsonDocument.Parse(json);
        return doc.RootElement.TryGetProperty("raw", out var rawElement) && rawElement.ValueKind == JsonValueKind.String
            ? rawElement.GetString()
            : null;
    }

    private string BuildBackfillDownloadsRelativePath(string configSnapshotPath, Guid jobId)
    {
        var runRoot = Path.GetDirectoryName(Path.GetDirectoryName(configSnapshotPath))
                      ?? throw new InvalidOperationException($"Invalid run config snapshot path: {configSnapshotPath}");
        return Path.Combine(runRoot, "downloads", jobId.ToString("N"), $"backfill-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}");
    }

    private Task<string> SaveJsonArtifactAsync(
        string configSnapshotPath,
        Guid jobId,
        string fileStem,
        string json,
        CancellationToken cancellationToken)
    {
        var runRoot = Path.GetDirectoryName(Path.GetDirectoryName(configSnapshotPath))
                      ?? throw new InvalidOperationException($"Invalid run config snapshot path: {configSnapshotPath}");
        var relative = Path.Combine(runRoot, "jobs", jobId.ToString("N"), "json", $"{fileStem}.json");
        return _artifactStore.SaveTextAsync(relative, json, cancellationToken);
    }

    private async Task<(IReadOnlyList<SeoAuditResult> SeoResults, IReadOnlyList<UrlFeatureRecord> FeatureRecords, int MissingMirrorCount, int AnalyzerFailureCount)> AnalyzeObservedUrlsAsync(
        string mirrorFolder,
        IReadOnlyList<string> urls,
        SeoWeights weights,
        Guid runId,
        Guid jobId,
        string? queryText,
        CancellationToken cancellationToken)
    {
        var seoResults = new List<SeoAuditResult>();
        var featureRecords = new List<UrlFeatureRecord>();
        var missingMirrorCount = 0;
        var analyzerFailureCount = 0;
        foreach (var url in urls)
        {
            try
            {
                var htmlPath = TryResolveMirroredHtmlPath(mirrorFolder, url);
                if (string.IsNullOrWhiteSpace(htmlPath) || !File.Exists(htmlPath))
                {
                    missingMirrorCount++;
                    continue;
                }

                var html = await File.ReadAllTextAsync(htmlPath, cancellationToken);
                var features = _offlineSeoAnalyzer.AnalyzeFeatures(url, html, weights, queryText);
                seoResults.Add(new SeoAuditResult(features.FinalUrl, features.CompositeScore, features.Signals));
                featureRecords.Add(new UrlFeatureRecord(
                    Guid.NewGuid(),
                    runId,
                    jobId,
                    features.CanonicalUrl,
                    features.Domain,
                    features.FinalUrl,
                    features.HttpStatusCode,
                    features.Https,
                    features.HasTitle,
                    features.TitleLength,
                    features.HasMetaDescription,
                    features.MetaDescriptionLength,
                    features.HasH1,
                    features.H1Count,
                    features.H2Count,
                    features.HasCanonical,
                    features.IsNoIndex,
                    features.HasHtmlLang,
                    features.HtmlLang,
                    features.HasStructuredData,
                    string.Join(", ", features.StructuredDataTypes),
                    features.HasAuthorSignal,
                    features.HasAuthorPageSignal,
                    features.HasAboutSignal,
                    features.HasContactSignal,
                    features.HasReferenceSignal,
                    features.HasFreshnessSignal,
                    features.ParsedUpdatedAtUtc,
                    features.ReadabilityScore,
                    features.TopicalCoverageScore,
                    features.CompositeScore,
                    JsonSerializer.Serialize(features),
                    features.HasSchemaProduct,
                    features.HasSchemaArticle,
                    features.HasSchemaReview,
                    features.HasSchemaFAQPage,
                    features.HasSchemaBreadcrumbList,
                    features.HasSchemaOrganization,
                    features.HasSchemaLocalBusiness,
                    features.HasSchemaOffer,
                    features.HasPublishedDate,
                    features.ParsedPublishedAtUtc,
                    features.HasModifiedDate,
                    features.ParsedModifiedAtUtc,
                    features.AgeInDaysAtAnalysis,
                    features.FreshnessBucket,
                    features.HasByline,
                    features.HasAuthorName,
                    features.HasEditorialPolicySignal,
                    features.HasReviewPolicySignal,
                    features.H3Count,
                    features.HeadingStructureScore,
                    features.WordCount,
                    features.InternalLinkCount,
                    features.OutboundLinkCount,
                    features.LanguageMatchesQuery,
                    features.QueryInTitle,
                    features.QueryInH1,
                    features.QueryTermCoverageBody,
                    features.QueryTermCoverageOverall,
                    features.HasPrice,
                    features.DetectedCurrency,
                    features.HasOfferCue,
                    features.HasAvailabilityCue,
                    features.HasRatingCue,
                    features.HasReviewStarsCue,
                    features.HasComparisonCue,
                    features.HasBestTopCue,
                    features.HasVsCompareCue,
                    features.PageType,
                    features.PageTypeConfidence,
                    features.PageTypeSource));
            }
            catch
            {
                analyzerFailureCount++;
            }
        }

        return (seoResults, featureRecords, missingMirrorCount, analyzerFailureCount);
    }

    public async Task<BackfillResult> BackfillFeaturesFromMirrorAsync(
        Guid runId,
        IEnumerable<Guid>? jobIds = null,
        CancellationToken cancellationToken = default)
    {
        var run = await _runRepository.GetRunAsync(runId, cancellationToken)
                  ?? throw new InvalidOperationException($"Run not found: {runId}");
        var project = await LoadProjectSnapshotAsync(run.ConfigSnapshotPath, cancellationToken);
        var allJobs = await _runRepository.ListRunJobsAsync(runId, cancellationToken);
        var requested = jobIds?.ToHashSet() ?? [];
        var selectedJobs = requested.Count == 0 ? allJobs : allJobs.Where(j => requested.Contains(j.Id)).ToList();
        var results = new List<BackfillJobResult>();

        foreach (var job in selectedJobs)
        {
            var mirrorRoot = _artifactStore.ResolvePath(Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(run.ConfigSnapshotPath))!, "downloads", job.Id.ToString("N")));
            if (!Directory.Exists(mirrorRoot))
            {
                var missing = "No mirror folder found for mirror-only feature backfill.";
                await _runRepository.SaveBackfillAuditAsync(new BackfillAuditRecord(Guid.NewGuid(), runId, job.Id, "mirror-features", DateTimeOffset.UtcNow, false, missing), cancellationToken);
                results.Add(new BackfillJobResult(job.Id, false, 0, 0, missing, 0, 0, 0, 0, 0));
                continue;
            }

            var observations = await _runRepository.ListUrlObservationsAsync(runId, job.Id, cancellationToken);
            var urls = observations.Select(o => o.CanonicalUrl).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var mirrorFolder = Directory.EnumerateDirectories(mirrorRoot, "*", SearchOption.AllDirectories)
                .FirstOrDefault(path => string.Equals(Path.GetFileName(path), "mirror", StringComparison.OrdinalIgnoreCase));
            if (string.IsNullOrWhiteSpace(mirrorFolder))
            {
                var missing = "No mirrored HTML folder found for mirror-only feature backfill.";
                await _runRepository.SaveBackfillAuditAsync(new BackfillAuditRecord(Guid.NewGuid(), runId, job.Id, "mirror-features", DateTimeOffset.UtcNow, false, missing), cancellationToken);
                results.Add(new BackfillJobResult(job.Id, false, 0, 0, missing, urls.Count, 0, urls.Count, 0, 0));
                continue;
            }

            var analysis = await AnalyzeObservedUrlsAsync(mirrorFolder, urls, project.SeoWeights, runId, job.Id, project.Queries.FirstOrDefault(q => q.Id == job.QueryId)?.BaseQuery, cancellationToken);
            foreach (var feature in analysis.FeatureRecords)
            {
                await _runRepository.SaveUrlFeatureAsync(feature, cancellationToken);
            }

            await _runRepository.SaveBackfillAuditAsync(new BackfillAuditRecord(Guid.NewGuid(), runId, job.Id, "mirror-features", DateTimeOffset.UtcNow, true, $"Recovered {analysis.FeatureRecords.Count} feature rows from mirror."), cancellationToken);
            var coverage = urls.Count == 0 ? 0d : (double)analysis.FeatureRecords.Count / urls.Count;
            results.Add(new BackfillJobResult(job.Id, true, urls.Count, analysis.FeatureRecords.Count, $"Recovered {analysis.FeatureRecords.Count} feature rows from mirror.", urls.Count, analysis.FeatureRecords.Count, analysis.MissingMirrorCount, analysis.AnalyzerFailureCount, coverage));
        }

        return new BackfillResult(runId, results.Count, results.Count(r => r.Success), results.Count(r => !r.Success), results);
    }

    private static string GuessSystemClass(string systemId)
    {
        return systemId is "google" or "bing" or "yahoo" or "duckduckgo" ? "SERP" : "LLM";
    }

    private static string? TryResolveMirroredHtmlPath(string mirrorFolder, string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var hostRoot = Path.Combine(mirrorFolder, uri.Host);
        var segments = uri.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        var combined = segments.Length == 0 ? hostRoot : Path.Combine(new[] { hostRoot }.Concat(segments).ToArray());
        var candidates = new List<string>();
        if (uri.AbsolutePath.EndsWith("/", StringComparison.Ordinal) || segments.Length == 0)
        {
            candidates.Add(Path.Combine(combined, "index.html"));
        }
        else
        {
            candidates.Add(combined);
            candidates.Add($"{combined}.html");
            candidates.Add(Path.Combine(combined, "index.html"));
        }

        foreach (var candidate in candidates.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (File.Exists(candidate))
            {
                return candidate;
            }
        }

        if (!Directory.Exists(hostRoot))
        {
            return null;
        }

        var filename = Path.GetFileName(uri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(filename))
        {
            return null;
        }

        return Directory.EnumerateFiles(hostRoot, $"{filename}*", SearchOption.AllDirectories).FirstOrDefault();
    }
}
