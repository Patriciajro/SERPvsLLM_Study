using App.Core.Contracts;
using App.Core.Interfaces;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace App.Persistence.Services;

public sealed class SqliteRunRepository : IRunRepository
{
    private readonly string _connectionString;

    public SqliteRunRepository(string dbPath)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(dbPath)!);
        _connectionString = new SqliteConnectionStringBuilder { DataSource = dbPath }.ToString();
        EnsureSchema();
    }

    public async Task SaveRunAsync(RunRecord run, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO runs (id, project_id, started_at_utc, ended_at_utc, status, config_snapshot_path)
VALUES ($id, $projectId, $startedAtUtc, $endedAtUtc, $status, $configSnapshotPath)
ON CONFLICT(id) DO UPDATE SET
  ended_at_utc = excluded.ended_at_utc,
  status = excluded.status,
  config_snapshot_path = excluded.config_snapshot_path;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", run.Id.ToString());
        cmd.Parameters.AddWithValue("$projectId", run.ProjectId.ToString());
        cmd.Parameters.AddWithValue("$startedAtUtc", run.StartedAtUtc.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$endedAtUtc", run.EndedAtUtc?.UtcDateTime.ToString("O") ?? string.Empty);
        cmd.Parameters.AddWithValue("$status", run.Status);
        cmd.Parameters.AddWithValue("$configSnapshotPath", run.ConfigSnapshotPath);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<RunRecord?> GetRunAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        const string sql = """
SELECT id, project_id, started_at_utc, ended_at_utc, status, config_snapshot_path
FROM runs
WHERE id = $id;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", runId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
        {
            return null;
        }

        return new RunRecord(
            Guid.Parse(reader.GetString(0)),
            Guid.Parse(reader.GetString(1)),
            DateTimeOffset.Parse(reader.GetString(2)),
            string.IsNullOrWhiteSpace(reader.GetString(3)) ? null : DateTimeOffset.Parse(reader.GetString(3)),
            reader.GetString(4),
            reader.GetString(5));
    }

    public async Task<IReadOnlyList<RunRecord>> ListRunsByProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        const string sql = """
SELECT id, project_id, started_at_utc, ended_at_utc, status, config_snapshot_path
FROM runs
WHERE project_id = $projectId
ORDER BY started_at_utc DESC;
""";

        var result = new List<RunRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$projectId", projectId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new RunRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                DateTimeOffset.Parse(reader.GetString(2)),
                string.IsNullOrWhiteSpace(reader.GetString(3)) ? null : DateTimeOffset.Parse(reader.GetString(3)),
                reader.GetString(4),
                reader.GetString(5)));
        }

        return result;
    }

    public async Task<IReadOnlyList<RunSummaryRecord>> ListRunSummariesByProjectAsync(Guid projectId, CancellationToken cancellationToken = default)
    {
        const string sql = """
SELECT
    r.id,
    r.project_id,
    r.started_at_utc,
    r.ended_at_utc,
    r.status,
    COUNT(j.id) AS total_jobs,
    COALESCE(SUM(CASE WHEN j.status = 'Completed' THEN 1 ELSE 0 END), 0) AS completed_jobs,
    COALESCE(SUM(CASE WHEN j.status = 'Failed' THEN 1 ELSE 0 END), 0) AS failed_jobs
FROM runs r
LEFT JOIN run_jobs j ON j.run_id = r.id
WHERE r.project_id = $projectId
GROUP BY r.id, r.project_id, r.started_at_utc, r.ended_at_utc, r.status
ORDER BY r.started_at_utc DESC;
""";

        var result = new List<RunSummaryRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$projectId", projectId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new RunSummaryRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                DateTimeOffset.Parse(reader.GetString(2)),
                string.IsNullOrWhiteSpace(reader.GetString(3)) ? null : DateTimeOffset.Parse(reader.GetString(3)),
                reader.GetString(4),
                reader.GetInt32(5),
                reader.GetInt32(6),
                reader.GetInt32(7)));
        }

        return result;
    }

    public async Task SaveRunJobAsync(RunJobRecord job, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO run_jobs (id, run_id, system_id, query_id, lang, status, current_step_index, last_failed_step_index, last_failed_step_name, last_failure_reason)
VALUES ($id, $runId, $systemId, $queryId, $lang, $status, $currentStepIndex, $lastFailedStepIndex, $lastFailedStepName, $lastFailureReason)
ON CONFLICT(id) DO UPDATE SET
  status = excluded.status,
  current_step_index = excluded.current_step_index,
  last_failed_step_index = excluded.last_failed_step_index,
  last_failed_step_name = excluded.last_failed_step_name,
  last_failure_reason = excluded.last_failure_reason;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", job.Id.ToString());
        cmd.Parameters.AddWithValue("$runId", job.RunId.ToString());
        cmd.Parameters.AddWithValue("$systemId", job.SystemId);
        cmd.Parameters.AddWithValue("$queryId", job.QueryId);
        cmd.Parameters.AddWithValue("$lang", job.Lang);
        cmd.Parameters.AddWithValue("$status", job.Status.ToString());
        cmd.Parameters.AddWithValue("$currentStepIndex", job.CurrentStepIndex);
        cmd.Parameters.AddWithValue("$lastFailedStepIndex", job.LastFailedStepIndex?.ToString() ?? string.Empty);
        cmd.Parameters.AddWithValue("$lastFailedStepName", job.LastFailedStepName ?? string.Empty);
        cmd.Parameters.AddWithValue("$lastFailureReason", job.LastFailureReason ?? string.Empty);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RunJobRecord>> ListRunJobsAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        const string sql = """
SELECT id, run_id, system_id, query_id, lang, status, current_step_index, last_failed_step_index, last_failed_step_name, last_failure_reason
FROM run_jobs
WHERE run_id = $runId
ORDER BY system_id, query_id;
""";

        var result = new List<RunJobRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new RunJobRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                Enum.Parse<RunJobStatus>(reader.GetString(5)),
                reader.GetInt32(6),
                ParseNullableInt(reader.GetString(7)),
                EmptyToNull(reader.GetString(8)),
                EmptyToNull(reader.GetString(9))));
        }

        return result;
    }

    public async Task<IReadOnlyList<HistoricalRunJobStateRecord>> ListHistoricalRunJobStatesAsync(Guid runId, CancellationToken cancellationToken = default)
    {
        const string sql = """
SELECT
    j.id,
    j.run_id,
    j.system_id,
    j.query_id,
    j.lang,
    j.status,
    j.current_step_index,
    j.last_failed_step_index,
    j.last_failed_step_name,
    j.last_failure_reason,
    e.at_utc
FROM run_jobs j
LEFT JOIN (
    SELECT job_id, MAX(at_utc) AS at_utc
    FROM run_step_events
    GROUP BY job_id
) e ON e.job_id = j.id
WHERE j.run_id = $runId
ORDER BY
    CASE j.status
        WHEN 'Failed' THEN 0
        WHEN 'WaitingForHuman' THEN 1
        WHEN 'Pending' THEN 2
        WHEN 'Running' THEN 3
        ELSE 4
    END,
    j.system_id,
    j.query_id,
    j.lang;
""";

        var result = new List<HistoricalRunJobStateRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new HistoricalRunJobStateRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                Enum.Parse<RunJobStatus>(reader.GetString(5)),
                reader.GetInt32(6),
                ParseNullableInt(reader.GetString(7)),
                EmptyToNull(reader.GetString(8)),
                EmptyToNull(reader.GetString(9)),
                string.IsNullOrWhiteSpace(reader.GetString(10)) ? null : DateTimeOffset.Parse(reader.GetString(10))));
        }

        return result;
    }

    public async Task AddStepEventAsync(RunStepEventRecord stepEvent, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO run_step_events (id, job_id, step_name, sequence, event_type, at_utc, payload_json)
VALUES ($id, $jobId, $stepName, $sequence, $eventType, $atUtc, $payloadJson);
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", stepEvent.Id.ToString());
        cmd.Parameters.AddWithValue("$jobId", stepEvent.JobId.ToString());
        cmd.Parameters.AddWithValue("$stepName", stepEvent.StepName);
        cmd.Parameters.AddWithValue("$sequence", stepEvent.Sequence);
        cmd.Parameters.AddWithValue("$eventType", stepEvent.EventType);
        cmd.Parameters.AddWithValue("$atUtc", stepEvent.AtUtc.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$payloadJson", stepEvent.PayloadJson ?? string.Empty);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RunStepEventRecord>> ListStepEventsAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        const string sql = """
SELECT id, job_id, step_name, sequence, event_type, at_utc, payload_json
FROM run_step_events
WHERE job_id = $jobId
ORDER BY sequence, at_utc;
""";

        var result = new List<RunStepEventRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$jobId", jobId.ToString());

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new RunStepEventRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                reader.GetString(2),
                reader.GetInt32(3),
                reader.GetString(4),
                DateTimeOffset.Parse(reader.GetString(5)),
                string.IsNullOrWhiteSpace(reader.GetString(6)) ? null : reader.GetString(6)));
        }

        return result;
    }

    public async Task SaveUrlObservationAsync(UrlObservation observation, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO run_url_observations (
  id, run_id, job_id, system_id, system_class, query_id, lang, raw_url, canonical_url, domain,
  observed_position, page_number, page_position, included_top20, extraction_method, observed_at_utc)
VALUES (
  $id, $runId, $jobId, $systemId, $systemClass, $queryId, $lang, $rawUrl, $canonicalUrl, $domain,
  $observedPosition, $pageNumber, $pagePosition, $includedTop20, $extractionMethod, $observedAtUtc)
ON CONFLICT(id) DO UPDATE SET
  raw_url = excluded.raw_url,
  canonical_url = excluded.canonical_url,
  domain = excluded.domain,
  observed_position = excluded.observed_position,
  page_number = excluded.page_number,
  page_position = excluded.page_position,
  included_top20 = excluded.included_top20,
  extraction_method = excluded.extraction_method,
  observed_at_utc = excluded.observed_at_utc;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", observation.Id.ToString());
        cmd.Parameters.AddWithValue("$runId", observation.RunId.ToString());
        cmd.Parameters.AddWithValue("$jobId", observation.JobId.ToString());
        cmd.Parameters.AddWithValue("$systemId", observation.SystemId);
        cmd.Parameters.AddWithValue("$systemClass", observation.SystemClass);
        cmd.Parameters.AddWithValue("$queryId", observation.QueryId);
        cmd.Parameters.AddWithValue("$lang", observation.Lang);
        cmd.Parameters.AddWithValue("$rawUrl", observation.RawUrl);
        cmd.Parameters.AddWithValue("$canonicalUrl", observation.CanonicalUrl);
        cmd.Parameters.AddWithValue("$domain", observation.Domain);
        cmd.Parameters.AddWithValue("$observedPosition", observation.ObservedPosition);
        cmd.Parameters.AddWithValue("$pageNumber", observation.PageNumber?.ToString() ?? string.Empty);
        cmd.Parameters.AddWithValue("$pagePosition", observation.PagePosition?.ToString() ?? string.Empty);
        cmd.Parameters.AddWithValue("$includedTop20", observation.IncludedTop20 ? 1 : 0);
        cmd.Parameters.AddWithValue("$extractionMethod", observation.ExtractionMethod);
        cmd.Parameters.AddWithValue("$observedAtUtc", observation.ObservedAtUtc.UtcDateTime.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UrlObservation>> ListUrlObservationsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default)
    {
        var sql = """
SELECT id, run_id, job_id, system_id, system_class, query_id, lang, raw_url, canonical_url, domain,
       observed_position, page_number, page_position, included_top20, extraction_method, observed_at_utc
FROM run_url_observations
WHERE run_id = $runId
""";
        if (jobId.HasValue)
        {
            sql += " AND job_id = $jobId";
        }

        sql += " ORDER BY system_id, query_id, lang, observed_position;";

        var result = new List<UrlObservation>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());
        if (jobId.HasValue)
        {
            cmd.Parameters.AddWithValue("$jobId", jobId.Value.ToString());
        }

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new UrlObservation(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                Guid.Parse(reader.GetString(2)),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetString(7),
                reader.GetString(8),
                reader.GetString(9),
                reader.GetInt32(10),
                string.IsNullOrWhiteSpace(reader.GetString(11)) ? null : int.Parse(reader.GetString(11)),
                string.IsNullOrWhiteSpace(reader.GetString(12)) ? null : int.Parse(reader.GetString(12)),
                reader.GetInt32(13) == 1,
                reader.GetString(14),
                DateTimeOffset.Parse(reader.GetString(15))));
        }

        return result;
    }

    public async Task SaveRejectedUrlObservationAsync(RejectedUrlObservationRecord record, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO rejected_url_observations (
  id, run_id, job_id, system_id, query_id, lang, raw_url, canonical_url, domain,
  rejection_category, rejection_reason, source_context, observed_at_utc)
VALUES (
  $id, $runId, $jobId, $systemId, $queryId, $lang, $rawUrl, $canonicalUrl, $domain,
  $rejectionCategory, $rejectionReason, $sourceContext, $observedAtUtc)
ON CONFLICT(id) DO UPDATE SET
  canonical_url = excluded.canonical_url,
  domain = excluded.domain,
  rejection_category = excluded.rejection_category,
  rejection_reason = excluded.rejection_reason,
  source_context = excluded.source_context,
  observed_at_utc = excluded.observed_at_utc;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", record.Id.ToString());
        cmd.Parameters.AddWithValue("$runId", record.RunId.ToString());
        cmd.Parameters.AddWithValue("$jobId", record.JobId.ToString());
        cmd.Parameters.AddWithValue("$systemId", record.SystemId);
        cmd.Parameters.AddWithValue("$queryId", record.QueryId);
        cmd.Parameters.AddWithValue("$lang", record.Lang);
        cmd.Parameters.AddWithValue("$rawUrl", record.RawUrl);
        cmd.Parameters.AddWithValue("$canonicalUrl", record.CanonicalUrl ?? string.Empty);
        cmd.Parameters.AddWithValue("$domain", record.Domain ?? string.Empty);
        cmd.Parameters.AddWithValue("$rejectionCategory", record.RejectionCategory);
        cmd.Parameters.AddWithValue("$rejectionReason", record.RejectionReason);
        cmd.Parameters.AddWithValue("$sourceContext", record.SourceContext);
        cmd.Parameters.AddWithValue("$observedAtUtc", record.ObservedAtUtc.UtcDateTime.ToString("O"));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<RejectedUrlObservationRecord>> ListRejectedUrlObservationsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default)
    {
        var sql = """
SELECT id, run_id, job_id, system_id, query_id, lang, raw_url, canonical_url, domain,
       rejection_category, rejection_reason, source_context, observed_at_utc
FROM rejected_url_observations
WHERE run_id = $runId
""";
        if (jobId.HasValue)
        {
            sql += " AND job_id = $jobId";
        }

        sql += " ORDER BY system_id, query_id, lang, observed_at_utc;";

        var result = new List<RejectedUrlObservationRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());
        if (jobId.HasValue)
        {
            cmd.Parameters.AddWithValue("$jobId", jobId.Value.ToString());
        }

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new RejectedUrlObservationRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                Guid.Parse(reader.GetString(2)),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                EmptyToNull(reader.GetString(7)),
                EmptyToNull(reader.GetString(8)),
                reader.GetString(9),
                reader.GetString(10),
                reader.GetString(11),
                DateTimeOffset.Parse(reader.GetString(12))));
        }

        return result;
    }

    public async Task SaveUrlFeatureAsync(UrlFeatureRecord feature, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO url_features (
  id, run_id, job_id, canonical_url, domain, final_url, http_status_code, https, has_title, title_length,
  has_meta_description, meta_description_length, has_h1, h1_count, h2_count, has_canonical, is_noindex,
  has_html_lang, html_lang, has_structured_data, structured_data_types_csv, has_author_signal,
  has_author_page_signal, has_about_signal, has_contact_signal, has_reference_signal,
  has_freshness_signal, parsed_updated_at_utc, readability_score, topical_coverage_score,
  composite_score, raw_features_json)
VALUES (
  $id, $runId, $jobId, $canonicalUrl, $domain, $finalUrl, $httpStatusCode, $https, $hasTitle, $titleLength,
  $hasMetaDescription, $metaDescriptionLength, $hasH1, $h1Count, $h2Count, $hasCanonical, $isNoIndex,
  $hasHtmlLang, $htmlLang, $hasStructuredData, $structuredDataTypesCsv, $hasAuthorSignal,
  $hasAuthorPageSignal, $hasAboutSignal, $hasContactSignal, $hasReferenceSignal,
  $hasFreshnessSignal, $parsedUpdatedAtUtc, $readabilityScore, $topicalCoverageScore,
  $compositeScore, $rawFeaturesJson)
ON CONFLICT(id) DO UPDATE SET
  final_url = excluded.final_url,
  http_status_code = excluded.http_status_code,
  https = excluded.https,
  has_title = excluded.has_title,
  title_length = excluded.title_length,
  has_meta_description = excluded.has_meta_description,
  meta_description_length = excluded.meta_description_length,
  has_h1 = excluded.has_h1,
  h1_count = excluded.h1_count,
  h2_count = excluded.h2_count,
  has_canonical = excluded.has_canonical,
  is_noindex = excluded.is_noindex,
  has_html_lang = excluded.has_html_lang,
  html_lang = excluded.html_lang,
  has_structured_data = excluded.has_structured_data,
  structured_data_types_csv = excluded.structured_data_types_csv,
  has_author_signal = excluded.has_author_signal,
  has_author_page_signal = excluded.has_author_page_signal,
  has_about_signal = excluded.has_about_signal,
  has_contact_signal = excluded.has_contact_signal,
  has_reference_signal = excluded.has_reference_signal,
  has_freshness_signal = excluded.has_freshness_signal,
  parsed_updated_at_utc = excluded.parsed_updated_at_utc,
  readability_score = excluded.readability_score,
  topical_coverage_score = excluded.topical_coverage_score,
  composite_score = excluded.composite_score,
  raw_features_json = excluded.raw_features_json;
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", feature.Id.ToString());
        cmd.Parameters.AddWithValue("$runId", feature.RunId.ToString());
        cmd.Parameters.AddWithValue("$jobId", feature.JobId.ToString());
        cmd.Parameters.AddWithValue("$canonicalUrl", feature.CanonicalUrl);
        cmd.Parameters.AddWithValue("$domain", feature.Domain);
        cmd.Parameters.AddWithValue("$finalUrl", feature.FinalUrl);
        cmd.Parameters.AddWithValue("$httpStatusCode", feature.HttpStatusCode?.ToString() ?? string.Empty);
        cmd.Parameters.AddWithValue("$https", feature.Https ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasTitle", feature.HasTitle ? 1 : 0);
        cmd.Parameters.AddWithValue("$titleLength", feature.TitleLength);
        cmd.Parameters.AddWithValue("$hasMetaDescription", feature.HasMetaDescription ? 1 : 0);
        cmd.Parameters.AddWithValue("$metaDescriptionLength", feature.MetaDescriptionLength);
        cmd.Parameters.AddWithValue("$hasH1", feature.HasH1 ? 1 : 0);
        cmd.Parameters.AddWithValue("$h1Count", feature.H1Count);
        cmd.Parameters.AddWithValue("$h2Count", feature.H2Count);
        cmd.Parameters.AddWithValue("$hasCanonical", feature.HasCanonical ? 1 : 0);
        cmd.Parameters.AddWithValue("$isNoIndex", feature.IsNoIndex ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasHtmlLang", feature.HasHtmlLang ? 1 : 0);
        cmd.Parameters.AddWithValue("$htmlLang", feature.HtmlLang ?? string.Empty);
        cmd.Parameters.AddWithValue("$hasStructuredData", feature.HasStructuredData ? 1 : 0);
        cmd.Parameters.AddWithValue("$structuredDataTypesCsv", feature.StructuredDataTypesCsv);
        cmd.Parameters.AddWithValue("$hasAuthorSignal", feature.HasAuthorSignal ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasAuthorPageSignal", feature.HasAuthorPageSignal ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasAboutSignal", feature.HasAboutSignal ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasContactSignal", feature.HasContactSignal ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasReferenceSignal", feature.HasReferenceSignal ? 1 : 0);
        cmd.Parameters.AddWithValue("$hasFreshnessSignal", feature.HasFreshnessSignal ? 1 : 0);
        cmd.Parameters.AddWithValue("$parsedUpdatedAtUtc", feature.ParsedUpdatedAtUtc?.UtcDateTime.ToString("O") ?? string.Empty);
        cmd.Parameters.AddWithValue("$readabilityScore", feature.ReadabilityScore);
        cmd.Parameters.AddWithValue("$topicalCoverageScore", feature.TopicalCoverageScore);
        cmd.Parameters.AddWithValue("$compositeScore", feature.CompositeScore);
        cmd.Parameters.AddWithValue("$rawFeaturesJson", feature.RawFeaturesJson);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UrlFeatureRecord>> ListUrlFeaturesAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default)
    {
        var sql = """
SELECT id, run_id, job_id, canonical_url, domain, final_url, http_status_code, https, has_title, title_length,
       has_meta_description, meta_description_length, has_h1, h1_count, h2_count, has_canonical, is_noindex,
       has_html_lang, html_lang, has_structured_data, structured_data_types_csv, has_author_signal,
       has_author_page_signal, has_about_signal, has_contact_signal, has_reference_signal,
       has_freshness_signal, parsed_updated_at_utc, readability_score, topical_coverage_score,
       composite_score, raw_features_json
FROM url_features
WHERE run_id = $runId
""";
        if (jobId.HasValue)
        {
            sql += " AND job_id = $jobId";
        }

        sql += " ORDER BY composite_score DESC, canonical_url;";

        var results = new List<UrlFeatureRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());
        if (jobId.HasValue)
        {
            cmd.Parameters.AddWithValue("$jobId", jobId.Value.ToString());
        }

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var rawJson = reader.GetString(31);
            var enriched = TryReadFeatureExtraction(rawJson);
            results.Add(new UrlFeatureRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                Guid.Parse(reader.GetString(2)),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                string.IsNullOrWhiteSpace(reader.GetString(6)) ? null : int.Parse(reader.GetString(6)),
                reader.GetInt32(7) == 1,
                reader.GetInt32(8) == 1,
                reader.GetInt32(9),
                reader.GetInt32(10) == 1,
                reader.GetInt32(11),
                reader.GetInt32(12) == 1,
                reader.GetInt32(13),
                reader.GetInt32(14),
                reader.GetInt32(15) == 1,
                reader.GetInt32(16) == 1,
                reader.GetInt32(17) == 1,
                string.IsNullOrWhiteSpace(reader.GetString(18)) ? null : reader.GetString(18),
                reader.GetInt32(19) == 1,
                reader.GetString(20),
                reader.GetInt32(21) == 1,
                reader.GetInt32(22) == 1,
                reader.GetInt32(23) == 1,
                reader.GetInt32(24) == 1,
                reader.GetInt32(25) == 1,
                reader.GetInt32(26) == 1,
                string.IsNullOrWhiteSpace(reader.GetString(27)) ? null : DateTimeOffset.Parse(reader.GetString(27)),
                reader.GetDouble(28),
                reader.GetDouble(29),
                reader.GetDouble(30),
                rawJson,
                enriched?.HasSchemaProduct ?? false,
                enriched?.HasSchemaArticle ?? false,
                enriched?.HasSchemaReview ?? false,
                enriched?.HasSchemaFAQPage ?? false,
                enriched?.HasSchemaBreadcrumbList ?? false,
                enriched?.HasSchemaOrganization ?? false,
                enriched?.HasSchemaLocalBusiness ?? false,
                enriched?.HasSchemaOffer ?? false,
                enriched?.HasPublishedDate ?? false,
                enriched?.ParsedPublishedAtUtc,
                enriched?.HasModifiedDate ?? false,
                enriched?.ParsedModifiedAtUtc,
                enriched?.AgeInDaysAtAnalysis,
                enriched?.FreshnessBucket ?? "unknown",
                enriched?.HasByline ?? false,
                enriched?.HasAuthorName ?? false,
                enriched?.HasEditorialPolicySignal ?? false,
                enriched?.HasReviewPolicySignal ?? false,
                enriched?.H3Count ?? 0,
                enriched?.HeadingStructureScore ?? 0,
                enriched?.WordCount ?? 0,
                enriched?.InternalLinkCount ?? 0,
                enriched?.OutboundLinkCount ?? 0,
                enriched?.LanguageMatchesQuery ?? false,
                enriched?.QueryInTitle ?? false,
                enriched?.QueryInH1 ?? false,
                enriched?.QueryTermCoverageBody ?? 0,
                enriched?.QueryTermCoverageOverall ?? 0,
                enriched?.HasPrice ?? false,
                enriched?.DetectedCurrency,
                enriched?.HasOfferCue ?? false,
                enriched?.HasAvailabilityCue ?? false,
                enriched?.HasRatingCue ?? false,
                enriched?.HasReviewStarsCue ?? false,
                enriched?.HasComparisonCue ?? false,
                enriched?.HasBestTopCue ?? false,
                enriched?.HasVsCompareCue ?? false,
                enriched?.PageType ?? "unknown",
                enriched?.PageTypeConfidence ?? 0,
                enriched?.PageTypeSource ?? "heuristic"));
        }

        return results;
    }

    public async Task SaveSeoAuditAsync(Guid runId, Guid jobId, SeoAuditResult result, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO seo_audits (id, run_id, job_id, url, composite_score, signals_json)
VALUES ($id, $runId, $jobId, $url, $compositeScore, $signalsJson);
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", Guid.NewGuid().ToString());
        cmd.Parameters.AddWithValue("$runId", runId.ToString());
        cmd.Parameters.AddWithValue("$jobId", jobId.ToString());
        cmd.Parameters.AddWithValue("$url", result.Url);
        cmd.Parameters.AddWithValue("$compositeScore", result.CompositeScore);
        cmd.Parameters.AddWithValue("$signalsJson", JsonSerializer.Serialize(result.Signals));
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SeoAuditResult>> ListSeoAuditsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default)
    {
        var sql = """
SELECT url, composite_score, signals_json
FROM seo_audits
WHERE run_id = $runId
""";

        if (jobId.HasValue)
        {
            sql += " AND job_id = $jobId";
        }

        sql += " ORDER BY composite_score DESC;";

        var results = new List<SeoAuditResult>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());
        if (jobId.HasValue)
        {
            cmd.Parameters.AddWithValue("$jobId", jobId.Value.ToString());
        }

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var url = reader.GetString(0);
            var score = reader.GetDouble(1);
            var signalsJson = reader.GetString(2);
            var signals = JsonSerializer.Deserialize<IReadOnlyList<SeoSignal>>(signalsJson) ?? [];
            results.Add(new SeoAuditResult(url, score, signals));
        }

        return results;
    }

    public async Task SaveBackfillAuditAsync(BackfillAuditRecord audit, CancellationToken cancellationToken = default)
    {
        const string sql = """
INSERT INTO backfill_audits (id, run_id, job_id, mode, at_utc, success, message)
VALUES ($id, $runId, $jobId, $mode, $atUtc, $success, $message);
""";

        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$id", audit.Id.ToString());
        cmd.Parameters.AddWithValue("$runId", audit.RunId.ToString());
        cmd.Parameters.AddWithValue("$jobId", audit.JobId.ToString());
        cmd.Parameters.AddWithValue("$mode", audit.Mode);
        cmd.Parameters.AddWithValue("$atUtc", audit.AtUtc.UtcDateTime.ToString("O"));
        cmd.Parameters.AddWithValue("$success", audit.Success ? 1 : 0);
        cmd.Parameters.AddWithValue("$message", audit.Message);
        await cmd.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BackfillAuditRecord>> ListBackfillAuditsAsync(Guid runId, Guid? jobId = null, CancellationToken cancellationToken = default)
    {
        var sql = """
SELECT id, run_id, job_id, mode, at_utc, success, message
FROM backfill_audits
WHERE run_id = $runId
""";
        if (jobId.HasValue)
        {
            sql += " AND job_id = $jobId";
        }

        sql += " ORDER BY at_utc;";

        var result = new List<BackfillAuditRecord>();
        await using var conn = new SqliteConnection(_connectionString);
        await conn.OpenAsync(cancellationToken);
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = sql;
        cmd.Parameters.AddWithValue("$runId", runId.ToString());
        if (jobId.HasValue)
        {
            cmd.Parameters.AddWithValue("$jobId", jobId.Value.ToString());
        }

        await using var reader = await cmd.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            result.Add(new BackfillAuditRecord(
                Guid.Parse(reader.GetString(0)),
                Guid.Parse(reader.GetString(1)),
                Guid.Parse(reader.GetString(2)),
                reader.GetString(3),
                DateTimeOffset.Parse(reader.GetString(4)),
                reader.GetInt32(5) == 1,
                reader.GetString(6)));
        }

        return result;
    }

    private void EnsureSchema()
    {
        using var conn = new SqliteConnection(_connectionString);
        conn.Open();

        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
CREATE TABLE IF NOT EXISTS runs (
  id TEXT PRIMARY KEY,
  project_id TEXT NOT NULL,
  started_at_utc TEXT NOT NULL,
  ended_at_utc TEXT NOT NULL,
  status TEXT NOT NULL,
  config_snapshot_path TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS run_jobs (
  id TEXT PRIMARY KEY,
  run_id TEXT NOT NULL,
  system_id TEXT NOT NULL,
  query_id TEXT NOT NULL,
  lang TEXT NOT NULL,
  status TEXT NOT NULL,
  current_step_index INTEGER NOT NULL,
  last_failed_step_index TEXT NOT NULL DEFAULT '',
  last_failed_step_name TEXT NOT NULL DEFAULT '',
  last_failure_reason TEXT NOT NULL DEFAULT ''
);

CREATE TABLE IF NOT EXISTS run_step_events (
  id TEXT PRIMARY KEY,
  job_id TEXT NOT NULL,
  step_name TEXT NOT NULL,
  sequence INTEGER NOT NULL,
  event_type TEXT NOT NULL,
  at_utc TEXT NOT NULL,
  payload_json TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS seo_audits (
  id TEXT PRIMARY KEY,
  run_id TEXT NOT NULL,
  job_id TEXT NOT NULL,
  url TEXT NOT NULL,
  composite_score REAL NOT NULL,
  signals_json TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS run_url_observations (
  id TEXT PRIMARY KEY,
  run_id TEXT NOT NULL,
  job_id TEXT NOT NULL,
  system_id TEXT NOT NULL,
  system_class TEXT NOT NULL,
  query_id TEXT NOT NULL,
  lang TEXT NOT NULL,
  raw_url TEXT NOT NULL,
  canonical_url TEXT NOT NULL,
  domain TEXT NOT NULL,
  observed_position INTEGER NOT NULL,
  page_number TEXT NOT NULL,
  page_position TEXT NOT NULL,
  included_top20 INTEGER NOT NULL,
  extraction_method TEXT NOT NULL,
  observed_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS url_features (
  id TEXT PRIMARY KEY,
  run_id TEXT NOT NULL,
  job_id TEXT NOT NULL,
  canonical_url TEXT NOT NULL,
  domain TEXT NOT NULL,
  final_url TEXT NOT NULL,
  http_status_code TEXT NOT NULL,
  https INTEGER NOT NULL,
  has_title INTEGER NOT NULL,
  title_length INTEGER NOT NULL,
  has_meta_description INTEGER NOT NULL,
  meta_description_length INTEGER NOT NULL,
  has_h1 INTEGER NOT NULL,
  h1_count INTEGER NOT NULL,
  h2_count INTEGER NOT NULL,
  has_canonical INTEGER NOT NULL,
  is_noindex INTEGER NOT NULL,
  has_html_lang INTEGER NOT NULL,
  html_lang TEXT NOT NULL,
  has_structured_data INTEGER NOT NULL,
  structured_data_types_csv TEXT NOT NULL,
  has_author_signal INTEGER NOT NULL,
  has_author_page_signal INTEGER NOT NULL,
  has_about_signal INTEGER NOT NULL,
  has_contact_signal INTEGER NOT NULL,
  has_reference_signal INTEGER NOT NULL,
  has_freshness_signal INTEGER NOT NULL,
  parsed_updated_at_utc TEXT NOT NULL,
  readability_score REAL NOT NULL,
  topical_coverage_score REAL NOT NULL,
  composite_score REAL NOT NULL,
  raw_features_json TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS rejected_url_observations (
  id TEXT PRIMARY KEY,
  run_id TEXT NOT NULL,
  job_id TEXT NOT NULL,
  system_id TEXT NOT NULL,
  query_id TEXT NOT NULL,
  lang TEXT NOT NULL,
  raw_url TEXT NOT NULL,
  canonical_url TEXT NOT NULL,
  domain TEXT NOT NULL,
  rejection_category TEXT NOT NULL,
  rejection_reason TEXT NOT NULL,
  source_context TEXT NOT NULL,
  observed_at_utc TEXT NOT NULL
);

CREATE TABLE IF NOT EXISTS backfill_audits (
  id TEXT PRIMARY KEY,
  run_id TEXT NOT NULL,
  job_id TEXT NOT NULL,
  mode TEXT NOT NULL,
  at_utc TEXT NOT NULL,
  success INTEGER NOT NULL,
  message TEXT NOT NULL
);
""";
        cmd.ExecuteNonQuery();

        EnsureColumn(conn, "run_jobs", "last_failed_step_index", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(conn, "run_jobs", "last_failed_step_name", "TEXT NOT NULL DEFAULT ''");
        EnsureColumn(conn, "run_jobs", "last_failure_reason", "TEXT NOT NULL DEFAULT ''");
    }

    private static void EnsureColumn(SqliteConnection conn, string tableName, string columnName, string columnDefinition)
    {
        using var cmd = conn.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({tableName});";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            if (string.Equals(reader.GetString(1), columnName, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        using var alter = conn.CreateCommand();
        alter.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinition};";
        alter.ExecuteNonQuery();
    }

    private static int? ParseNullableInt(string value)
    {
        return int.TryParse(value, out var parsed) ? parsed : null;
    }

    private static string? EmptyToNull(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    private static UrlFeatureExtraction? TryReadFeatureExtraction(string rawJson)
    {
        if (string.IsNullOrWhiteSpace(rawJson))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<UrlFeatureExtraction>(rawJson);
        }
        catch
        {
            return null;
        }
    }
}
