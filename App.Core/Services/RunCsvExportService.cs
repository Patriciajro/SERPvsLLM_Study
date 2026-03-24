using System.Text;
using System.Text.Json;
using App.Core.Interfaces;

namespace App.Core.Services;

public sealed class RunCsvExportService
{
    private readonly IRunRepository _runRepository;
    private readonly IArtifactStore _artifactStore;

    public RunCsvExportService(IRunRepository runRepository, IArtifactStore artifactStore)
    {
        _runRepository = runRepository;
        _artifactStore = artifactStore;
    }

    public async Task<string> ExportAsync(Guid runId, string outputFolder, CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(outputFolder);

        var run = await _runRepository.GetRunAsync(runId, cancellationToken)
                  ?? throw new InvalidOperationException($"Run not found: {runId}");
        var jobs = await _runRepository.ListRunJobsAsync(runId, cancellationToken);
        var seo = await _runRepository.ListSeoAuditsAsync(runId, null, cancellationToken);
        var observations = await _runRepository.ListUrlObservationsAsync(runId, null, cancellationToken);
        var features = await _runRepository.ListUrlFeaturesAsync(runId, null, cancellationToken);
        var backfills = await _runRepository.ListBackfillAuditsAsync(runId, null, cancellationToken);
        var queries = await LoadQueriesAsync(_artifactStore.ResolvePath(run.ConfigSnapshotPath), cancellationToken);

        var events = new List<Contracts.RunStepEventRecord>();
        foreach (var job in jobs)
        {
            var jobEvents = await _runRepository.ListStepEventsAsync(job.Id, cancellationToken);
            events.AddRange(jobEvents);
        }

        await File.WriteAllTextAsync(Path.Combine(outputFolder, "runs.csv"), BuildRunsCsv([run]), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "run_jobs.csv"), BuildJobsCsv(jobs), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "queries.csv"), BuildQueriesCsv(queries), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "run_step_events.csv"), BuildEventsCsv(events), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "url_observations.csv"), BuildObservationsCsv(observations), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "url_features.csv"), BuildFeaturesCsv(features), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "backfill_audits.csv"), BuildBackfillsCsv(backfills), Encoding.UTF8, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(outputFolder, "seo_audits.csv"), BuildSeoCsv(seo), Encoding.UTF8, cancellationToken);

        return outputFolder;
    }

    private static string BuildRunsCsv(IReadOnlyList<Contracts.RunRecord> runs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("run_id,project_id,started_at_utc,ended_at_utc,status,config_snapshot_path");
        foreach (var run in runs)
        {
            sb.AppendLine(string.Join(',',
                Csv(run.Id),
                Csv(run.ProjectId),
                Csv(run.StartedAtUtc),
                Csv(run.EndedAtUtc),
                Csv(run.Status),
                Csv(run.ConfigSnapshotPath)));
        }

        return sb.ToString();
    }

    private static string BuildJobsCsv(IReadOnlyList<Contracts.RunJobRecord> jobs)
    {
        var sb = new StringBuilder();
        sb.AppendLine("job_id,run_id,system_id,query_id,lang,status,current_step_index");
        foreach (var job in jobs)
        {
            sb.AppendLine(string.Join(',',
                Csv(job.Id),
                Csv(job.RunId),
                Csv(job.SystemId),
                Csv(job.QueryId),
                Csv(job.Lang),
                Csv(job.Status),
                Csv(job.CurrentStepIndex)));
        }

        return sb.ToString();
    }

    private static string BuildEventsCsv(IReadOnlyList<Contracts.RunStepEventRecord> events)
    {
        var sb = new StringBuilder();
        sb.AppendLine("event_id,job_id,step_name,sequence,event_type,at_utc,payload_json");
        foreach (var item in events.OrderBy(e => e.AtUtc))
        {
            sb.AppendLine(string.Join(',',
                Csv(item.Id),
                Csv(item.JobId),
                Csv(item.StepName),
                Csv(item.Sequence),
                Csv(item.EventType),
                Csv(item.AtUtc),
                Csv(item.PayloadJson)));
        }

        return sb.ToString();
    }

    private static string BuildSeoCsv(IReadOnlyList<Contracts.SeoAuditResult> seo)
    {
        var sb = new StringBuilder();
        sb.AppendLine("url,composite_score,signals_count");
        foreach (var item in seo)
        {
            sb.AppendLine(string.Join(',',
                Csv(item.Url),
                Csv(item.CompositeScore),
                Csv(item.Signals.Count)));
        }

        return sb.ToString();
    }

    private static string BuildQueriesCsv(IReadOnlyList<Contracts.QuerySpec> queries)
    {
        var sb = new StringBuilder();
        sb.AppendLine("query_id,base_query,lang,intent_class,ad_use_case,vertical,locality_flag,seasonal_flag,brand_flag,target_results,serp_pages");
        foreach (var query in queries)
        {
            sb.AppendLine(string.Join(',',
                Csv(query.Id),
                Csv(query.BaseQuery),
                Csv(query.Lang),
                Csv(query.IntentClass),
                Csv(query.AdUseCase),
                Csv(query.Vertical),
                Csv(query.LocalityFlag),
                Csv(query.SeasonalFlag),
                Csv(query.BrandFlag),
                Csv(query.TargetResults),
                Csv(query.SerpPages)));
        }

        return sb.ToString();
    }

    private static string BuildObservationsCsv(IReadOnlyList<Contracts.UrlObservation> observations)
    {
        var sb = new StringBuilder();
        sb.AppendLine("observation_id,run_id,job_id,system_id,system_class,query_id,lang,raw_url,canonical_url,domain,observed_position,page_number,page_position,included_top20,extraction_method,observed_at_utc");
        foreach (var item in observations)
        {
            sb.AppendLine(string.Join(',',
                Csv(item.Id),
                Csv(item.RunId),
                Csv(item.JobId),
                Csv(item.SystemId),
                Csv(item.SystemClass),
                Csv(item.QueryId),
                Csv(item.Lang),
                Csv(item.RawUrl),
                Csv(item.CanonicalUrl),
                Csv(item.Domain),
                Csv(item.ObservedPosition),
                Csv(item.PageNumber),
                Csv(item.PagePosition),
                Csv(item.IncludedTop20),
                Csv(item.ExtractionMethod),
                Csv(item.ObservedAtUtc)));
        }

        return sb.ToString();
    }

    private static string BuildFeaturesCsv(IReadOnlyList<Contracts.UrlFeatureRecord> features)
    {
        var sb = new StringBuilder();
        sb.AppendLine("feature_id,run_id,job_id,canonical_url,domain,final_url,https,has_title,title_length,has_meta_description,meta_description_length,has_h1,h1_count,h2_count,has_canonical,is_noindex,has_html_lang,html_lang,has_structured_data,structured_data_types_csv,has_author_signal,has_author_page_signal,has_about_signal,has_contact_signal,has_reference_signal,has_freshness_signal,parsed_updated_at_utc,readability_score,topical_coverage_score,composite_score");
        foreach (var item in features)
        {
            sb.AppendLine(string.Join(',',
                Csv(item.Id),
                Csv(item.RunId),
                Csv(item.JobId),
                Csv(item.CanonicalUrl),
                Csv(item.Domain),
                Csv(item.FinalUrl),
                Csv(item.Https),
                Csv(item.HasTitle),
                Csv(item.TitleLength),
                Csv(item.HasMetaDescription),
                Csv(item.MetaDescriptionLength),
                Csv(item.HasH1),
                Csv(item.H1Count),
                Csv(item.H2Count),
                Csv(item.HasCanonical),
                Csv(item.IsNoIndex),
                Csv(item.HasHtmlLang),
                Csv(item.HtmlLang),
                Csv(item.HasStructuredData),
                Csv(item.StructuredDataTypesCsv),
                Csv(item.HasAuthorSignal),
                Csv(item.HasAuthorPageSignal),
                Csv(item.HasAboutSignal),
                Csv(item.HasContactSignal),
                Csv(item.HasReferenceSignal),
                Csv(item.HasFreshnessSignal),
                Csv(item.ParsedUpdatedAtUtc),
                Csv(item.ReadabilityScore),
                Csv(item.TopicalCoverageScore),
                Csv(item.CompositeScore)));
        }

        return sb.ToString();
    }

    private static string BuildBackfillsCsv(IReadOnlyList<Contracts.BackfillAuditRecord> audits)
    {
        var sb = new StringBuilder();
        sb.AppendLine("audit_id,run_id,job_id,mode,at_utc,success,message");
        foreach (var item in audits)
        {
            sb.AppendLine(string.Join(',',
                Csv(item.Id),
                Csv(item.RunId),
                Csv(item.JobId),
                Csv(item.Mode),
                Csv(item.AtUtc),
                Csv(item.Success),
                Csv(item.Message)));
        }

        return sb.ToString();
    }

    private static async Task<IReadOnlyList<Contracts.QuerySpec>> LoadQueriesAsync(string configSnapshotPath, CancellationToken cancellationToken)
    {
        if (!File.Exists(configSnapshotPath))
        {
            return [];
        }

        var json = await File.ReadAllTextAsync(configSnapshotPath, cancellationToken);
        var project = JsonSerializer.Deserialize<Contracts.ProjectDefinition>(json);
        return project?.Queries ?? [];
    }

    private static string Csv(object? value)
    {
        var text = value?.ToString() ?? string.Empty;
        if (!text.Contains(',') && !text.Contains('"') && !text.Contains('\n') && !text.Contains('\r'))
        {
            return text;
        }

        return $"\"{text.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }
}
