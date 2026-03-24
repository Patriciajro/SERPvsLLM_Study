using System.Text.Json;
using App.Core.Contracts;
using App.Core.Interfaces;
using ClosedXML.Excel;

namespace App.Core.Services;

public sealed class RunExcelExportService
{
    private readonly IRunRepository _runRepository;
    private readonly IArtifactStore _artifactStore;

    public RunExcelExportService(IRunRepository runRepository, IArtifactStore artifactStore)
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
        var events = new List<RunStepEventRecord>();
        foreach (var job in jobs)
        {
            events.AddRange(await _runRepository.ListStepEventsAsync(job.Id, cancellationToken));
        }

        var observations = await _runRepository.ListUrlObservationsAsync(runId, null, cancellationToken);
        var rejectedUrls = await _runRepository.ListRejectedUrlObservationsAsync(runId, null, cancellationToken);
        var features = await _runRepository.ListUrlFeaturesAsync(runId, null, cancellationToken);
        var backfills = await _runRepository.ListBackfillAuditsAsync(runId, null, cancellationToken);
        var seo = await _runRepository.ListSeoAuditsAsync(runId, null, cancellationToken);
        var queries = await LoadQueriesAsync(_artifactStore.ResolvePath(run.ConfigSnapshotPath), cancellationToken);

        var queryMap = queries.ToDictionary(q => q.Id, StringComparer.OrdinalIgnoreCase);
        var featureMap = features
            .GroupBy(f => Norm(f.CanonicalUrl), StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(x => x.CompositeScore).First(), StringComparer.OrdinalIgnoreCase);
        var seoMap = seo.ToDictionary(s => Norm(s.Url), StringComparer.OrdinalIgnoreCase);

        var inclusion = BuildInclusionRows(observations, queryMap, featureMap, seoMap);
        var rank = inclusion.Where(r => r[6] is true).Select(r => new InclusionRow(r).ToRankArray()).ToList();
        var overlap = BuildOverlapRows(observations);
        var diversity = BuildDiversityRows(observations);
        var longTail = BuildLongTailRows(rank);
        var language = BuildLanguageRows(rank, diversity);
        var actionable = BuildActionableRows(rank);
        var pageTypeSummary = BuildPageTypeSummary(rank);
        var rejectedSummary = BuildRejectedUrlSummary(rejectedUrls);
        var quality = BuildSystemDataQuality(jobs, observations, rejectedUrls, features);
        var signalsLong = BuildSignalsLong(features);
        var coverage = BuildCoverageRows(jobs, queries, observations, rejectedUrls, features, inclusion, rank);
        var readiness = BuildSignalReadiness(jobs, queries, observations, rejectedUrls, features, rank);
        var chapter = BuildChapterRows(run, jobs, queries, observations, rejectedUrls, inclusion, overlap, diversity, language);

        using var workbook = new XLWorkbook();
        WriteNotesSheet(workbook.AddWorksheet("README_Method"), run, jobs.Count, queries.Count, observations.Count, features.Count);
        WriteDefinitionsSheet(workbook.AddWorksheet("Definitions"));
        WriteUniverseDefinitionSheet(workbook.AddWorksheet("Accepted_Universe_Definition"));
        WriteTable(workbook.AddWorksheet("Study_Coverage"), "StudyCoverage", ["metric", "value", "status", "note"], coverage);
        WriteTable(workbook.AddWorksheet("Raw_Runs"), "RawRuns", ["run_id", "project_id", "started_at_utc", "ended_at_utc", "status", "config_snapshot_path"],
            [new object?[] { run.Id, run.ProjectId, run.StartedAtUtc, run.EndedAtUtc, run.Status, run.ConfigSnapshotPath }]);
        WriteTable(workbook.AddWorksheet("Raw_Jobs"), "RawJobs", ["job_id", "run_id", "system_id", "query_id", "lang", "status", "current_step_index"],
            jobs.Select(j => new object?[] { j.Id, j.RunId, j.SystemId, j.QueryId, j.Lang, j.Status, j.CurrentStepIndex }));
        WriteTable(workbook.AddWorksheet("Raw_Queries"), "RawQueries", ["query_id", "base_query", "lang", "intent_class", "ad_use_case", "vertical", "locality_flag", "seasonal_flag", "brand_flag", "target_results", "serp_pages", "notes"],
            queries.Select(q => new object?[] { q.Id, q.BaseQuery, q.Lang, q.IntentClass, q.AdUseCase, q.Vertical, q.LocalityFlag, q.SeasonalFlag, q.BrandFlag, q.TargetResults, q.SerpPages, q.Notes }));
        WriteTable(workbook.AddWorksheet("Raw_Url_Observations"), "RawUrlObservations", ["observation_id", "run_id", "job_id", "system_id", "system_class", "query_id", "lang", "raw_url", "canonical_url", "domain", "observed_position", "page_number", "page_position", "included_top20", "extraction_method", "observed_at_utc"],
            observations.Select(o => new object?[] { o.Id, o.RunId, o.JobId, o.SystemId, o.SystemClass, o.QueryId, o.Lang, o.RawUrl, o.CanonicalUrl, o.Domain, o.ObservedPosition, o.PageNumber, o.PagePosition, o.IncludedTop20, o.ExtractionMethod, o.ObservedAtUtc }));
        WriteTable(workbook.AddWorksheet("Raw_Rejected_Urls"), "RawRejectedUrls", ["run_id", "job_id", "system_id", "query_id", "lang", "raw_url", "canonical_url", "domain", "rejection_category", "rejection_reason", "source_context", "observed_at_utc"],
            rejectedUrls.Select(r => new object?[] { r.RunId, r.JobId, r.SystemId, r.QueryId, r.Lang, r.RawUrl, r.CanonicalUrl, r.Domain, r.RejectionCategory, r.RejectionReason, r.SourceContext, r.ObservedAtUtc }));
        WriteTable(workbook.AddWorksheet("Raw_Url_Features"), "RawUrlFeatures", ["feature_id", "run_id", "job_id", "canonical_url", "domain", "final_url", "http_status_code", "https", "has_title", "title_length", "has_meta_description", "meta_description_length", "has_h1", "h1_count", "h2_count", "h3_count", "has_canonical", "is_noindex", "has_html_lang", "html_lang", "has_structured_data", "structured_data_types_csv", "has_schema_product", "has_schema_article", "has_schema_review", "has_schema_faqpage", "has_schema_breadcrumblist", "has_schema_organization", "has_schema_localbusiness", "has_schema_offer", "has_author_signal", "has_author_page_signal", "has_about_signal", "has_contact_signal", "has_reference_signal", "has_editorial_policy_signal", "has_review_policy_signal", "has_freshness_signal", "parsed_published_at_utc", "parsed_updated_at_utc", "freshness_bucket", "age_in_days", "word_count", "internal_link_count", "outbound_link_count", "language_matches_query", "query_in_title", "query_in_h1", "query_term_coverage_body", "query_term_coverage_overall", "has_price", "detected_currency", "has_offer_cue", "has_availability_cue", "has_rating_cue", "has_review_stars_cue", "has_comparison_cue", "has_best_top_cue", "has_vs_compare_cue", "page_type", "page_type_confidence", "page_type_source", "readability_score", "topical_coverage_score", "composite_score"],
            features.Select(f => new object?[] { f.Id, f.RunId, f.JobId, f.CanonicalUrl, f.Domain, f.FinalUrl, f.HttpStatusCode, f.Https, f.HasTitle, f.TitleLength, f.HasMetaDescription, f.MetaDescriptionLength, f.HasH1, f.H1Count, f.H2Count, f.H3Count, f.HasCanonical, f.IsNoIndex, f.HasHtmlLang, f.HtmlLang, f.HasStructuredData, f.StructuredDataTypesCsv, f.HasSchemaProduct, f.HasSchemaArticle, f.HasSchemaReview, f.HasSchemaFAQPage, f.HasSchemaBreadcrumbList, f.HasSchemaOrganization, f.HasSchemaLocalBusiness, f.HasSchemaOffer, f.HasAuthorSignal, f.HasAuthorPageSignal, f.HasAboutSignal, f.HasContactSignal, f.HasReferenceSignal, f.HasEditorialPolicySignal, f.HasReviewPolicySignal, f.HasFreshnessSignal, f.ParsedPublishedAtUtc, f.ParsedUpdatedAtUtc, f.FreshnessBucket, f.AgeInDaysAtAnalysis, f.WordCount, f.InternalLinkCount, f.OutboundLinkCount, f.LanguageMatchesQuery, f.QueryInTitle, f.QueryInH1, f.QueryTermCoverageBody, f.QueryTermCoverageOverall, f.HasPrice, f.DetectedCurrency, f.HasOfferCue, f.HasAvailabilityCue, f.HasRatingCue, f.HasReviewStarsCue, f.HasComparisonCue, f.HasBestTopCue, f.HasVsCompareCue, f.PageType, f.PageTypeConfidence, f.PageTypeSource, f.ReadabilityScore, f.TopicalCoverageScore, f.CompositeScore }));
        WriteTable(workbook.AddWorksheet("Raw_Signals_Long"), "RawSignalsLong", ["run_id", "job_id", "canonical_url", "signal_name", "signal_value", "signal_binary", "signal_numeric", "source"], signalsLong);
        WriteTable(workbook.AddWorksheet("Raw_Signals_Wide"), "RawSignalsWide", ["run_id", "job_id", "canonical_url", "domain", "https", "has_title", "title_length", "has_meta_description", "meta_description_length", "has_h1", "h1_count", "h2_count", "h3_count", "has_canonical", "is_noindex", "has_html_lang", "has_structured_data", "has_schema_product", "has_schema_article", "has_schema_review", "has_author_signal", "has_author_page_signal", "has_about_signal", "has_contact_signal", "has_reference_signal", "has_editorial_policy_signal", "has_review_policy_signal", "has_freshness_signal", "word_count", "language_matches_query", "has_price", "has_offer_cue", "has_availability_cue", "has_rating_cue", "has_comparison_cue", "page_type", "readability_score", "topical_coverage_score", "composite_score"],
            features.Select(f => new object?[] { f.RunId, f.JobId, f.CanonicalUrl, f.Domain, f.Https, f.HasTitle, f.TitleLength, f.HasMetaDescription, f.MetaDescriptionLength, f.HasH1, f.H1Count, f.H2Count, f.H3Count, f.HasCanonical, f.IsNoIndex, f.HasHtmlLang, f.HasStructuredData, f.HasSchemaProduct, f.HasSchemaArticle, f.HasSchemaReview, f.HasAuthorSignal, f.HasAuthorPageSignal, f.HasAboutSignal, f.HasContactSignal, f.HasReferenceSignal, f.HasEditorialPolicySignal, f.HasReviewPolicySignal, f.HasFreshnessSignal, f.WordCount, f.LanguageMatchesQuery, f.HasPrice, f.HasOfferCue, f.HasAvailabilityCue, f.HasRatingCue, f.HasComparisonCue, f.PageType, f.ReadabilityScore, f.TopicalCoverageScore, f.CompositeScore }));
        WriteTable(workbook.AddWorksheet("Raw_Backfill"), "RawBackfill", ["audit_id", "run_id", "job_id", "mode", "at_utc", "success", "message"],
            backfills.Select(b => new object?[] { b.Id, b.RunId, b.JobId, b.Mode, b.AtUtc, b.Success, b.Message }));
        WriteTable(workbook.AddWorksheet("Raw_Events"), "RawEvents", ["event_id", "job_id", "step_name", "sequence", "event_type", "at_utc", "payload_json"],
            events.OrderBy(e => e.AtUtc).Select(e => new object?[] { e.Id, e.JobId, e.StepName, e.Sequence, e.EventType, e.AtUtc, e.PayloadJson }));
        WriteTable(workbook.AddWorksheet("Model_Inclusion"), "ModelInclusion", ["query_id", "lang", "system_id", "system_class", "canonical_url", "domain", "included_top20", "observed_position", "top10_flag", "long_tail_flag", "intent_class", "ad_use_case", "vertical", "locality_flag", "seasonal_flag", "brand_flag", "composite_score", "readability_score", "topical_coverage_score", "has_structured_data", "has_schema_product", "has_schema_article", "has_schema_review", "has_author_signal", "has_author_page_signal", "has_about_signal", "has_contact_signal", "has_reference_signal", "has_editorial_policy_signal", "has_review_policy_signal", "has_freshness_signal", "has_title", "has_meta_description", "has_h1", "has_canonical", "is_noindex", "https", "word_count", "language_matches_query", "has_price", "has_offer_cue", "has_availability_cue", "has_rating_cue", "has_comparison_cue", "page_type", "page_type_confidence"], inclusion);
        WriteTable(workbook.AddWorksheet("Model_Rank"), "ModelRank", ["query_id", "lang", "system_id", "system_class", "canonical_url", "domain", "observed_position", "top10_flag", "long_tail_flag", "intent_class", "ad_use_case", "vertical", "composite_score", "readability_score", "topical_coverage_score", "has_structured_data", "has_schema_product", "has_schema_article", "has_schema_review", "has_author_signal", "has_author_page_signal", "has_about_signal", "has_contact_signal", "has_reference_signal", "has_editorial_policy_signal", "has_review_policy_signal", "has_freshness_signal", "has_title", "has_meta_description", "has_h1", "has_canonical", "is_noindex", "https", "word_count", "language_matches_query", "has_price", "has_offer_cue", "has_availability_cue", "has_rating_cue", "has_comparison_cue", "page_type", "page_type_confidence"], rank);
        WriteTable(workbook.AddWorksheet("Overlap_By_Query"), "OverlapByQuery", ["query_id", "lang", "system_a", "system_b", "set_a_count", "set_b_count", "intersection_count", "union_count", "jaccard", "overlap_at_20"], overlap);
        WriteTable(workbook.AddWorksheet("Domain_Diversity"), "DomainDiversity", ["query_id", "lang", "system_id", "system_class", "observed_url_count", "unique_domains", "top_domain", "top_domain_share", "top_3_domain_share", "hhi"], diversity);
        WriteTable(workbook.AddWorksheet("LongTail_Lift"), "LongTailLift", ["query_id", "lang", "system_id", "system_class", "top10_count", "positions_11_20_count", "long_tail_ratio"], longTail);
        WriteTable(workbook.AddWorksheet("Language_Comparison"), "LanguageComparison", ["lang", "system_id", "system_class", "query_count", "included_url_count", "avg_observed_rank", "avg_composite_score", "avg_top_domain_share", "avg_unique_domains"], language);
        WriteTable(workbook.AddWorksheet("Actionable_Signals"), "ActionableSignals", ["lang", "intent_class", "ad_use_case", "vertical", "system_id", "system_class", "page_type", "included_url_count", "avg_composite_score", "structured_data_rate", "freshness_rate", "author_signal_rate", "canonical_rate", "comparison_cue_rate", "price_cue_rate", "rating_cue_rate", "top10_rate"], actionable);
        WriteTable(workbook.AddWorksheet("Rejected_Url_Summary"), "RejectedUrlSummary", ["system_id", "lang", "rejection_category", "rejection_reason", "rejected_count", "share_of_rejections", "distinct_domains", "top_domains_csv"], rejectedSummary);
        WriteTable(workbook.AddWorksheet("System_Data_Quality"), "SystemDataQuality", ["system_id", "lang", "jobs_total", "jobs_completed", "jobs_failed", "accepted_url_count", "rejected_url_count", "rejection_rate", "extraction_artifact_rate", "distinct_accepted_urls", "distinct_feature_urls", "feature_coverage_ratio", "rank_availability_ratio", "page_type_completeness_ratio", "structured_data_completeness_ratio", "freshness_completeness_ratio", "trust_signal_completeness_ratio", "note"], quality);
        WriteTable(workbook.AddWorksheet("Signal_Readiness"), "SignalReadiness", ["scope", "ready", "note"], readiness);
        WriteTable(workbook.AddWorksheet("PageType_Summary"), "PageTypeSummary", ["query_id", "lang", "system_id", "system_class", "page_type", "count", "share", "avg_rank", "avg_composite_score"], pageTypeSummary);
        WriteTable(workbook.AddWorksheet("Chapter_Tables"), "ChapterTables", ["section", "metric", "value", "note"], chapter);
        WriteTable(workbook.AddWorksheet("Chapter_Figures"), "ChapterFigures", ["figure_id", "figure_title", "source_sheet", "metric_x", "metric_y", "note"], BuildFigureRows());
        WriteTable(workbook.AddWorksheet("Summary"), "Summary", ["metric", "value"], BuildSummary(run, jobs, queries, observations, rejectedUrls, features, overlap, readiness));

        var outputPath = Path.Combine(outputFolder, $"run-{runId:N}-results.xlsx");
        workbook.SaveAs(outputPath);
        return outputPath;
    }

    private static List<object?[]> BuildInclusionRows(IReadOnlyList<UrlObservation> observations, IReadOnlyDictionary<string, QuerySpec> queries, IReadOnlyDictionary<string, UrlFeatureRecord> features, IReadOnlyDictionary<string, SeoAuditResult> seo)
    {
        var rows = new List<object?[]>();
        foreach (var queryLang in observations.GroupBy(o => Key(o.QueryId, o.Lang), StringComparer.OrdinalIgnoreCase))
        {
            var queryId = Part(queryLang.Key, 0);
            var lang = Part(queryLang.Key, 1);
            var urls = queryLang.Select(o => Norm(o.CanonicalUrl)).Where(u => !string.IsNullOrWhiteSpace(u)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var systems = queryLang.Select(o => o.SystemId).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            queries.TryGetValue(queryId, out var query);
            foreach (var systemId in systems)
            {
                foreach (var canonicalUrl in urls)
                {
                    var rep = queryLang.Where(o => systemId.Equals(o.SystemId, StringComparison.OrdinalIgnoreCase) && canonicalUrl.Equals(Norm(o.CanonicalUrl), StringComparison.OrdinalIgnoreCase)).OrderBy(o => o.ObservedPosition).ThenBy(o => o.ObservedAtUtc).FirstOrDefault();
                    features.TryGetValue(canonicalUrl, out var feature);
                    seo.TryGetValue(canonicalUrl, out var audit);
                    rows.Add(
                    [
                        queryId, lang, systemId, GuessClass(systemId), canonicalUrl, feature?.Domain ?? rep?.Domain ?? DomainOf(canonicalUrl),
                        rep is not null, rep?.ObservedPosition, rep is not null && rep.ObservedPosition <= 10, rep is not null && rep.ObservedPosition is >= 11 and <= 20,
                        query?.IntentClass ?? "commercial-consideration", query?.AdUseCase ?? "product-service", query?.Vertical ?? "unspecified",
                        query?.LocalityFlag ?? false, query?.SeasonalFlag ?? false, query?.BrandFlag ?? false,
                        feature?.CompositeScore ?? audit?.CompositeScore, feature?.ReadabilityScore, feature?.TopicalCoverageScore,
                        feature?.HasStructuredData, feature?.HasSchemaProduct, feature?.HasSchemaArticle, feature?.HasSchemaReview,
                        feature?.HasAuthorSignal, feature?.HasAuthorPageSignal, feature?.HasAboutSignal, feature?.HasContactSignal,
                        feature?.HasReferenceSignal, feature?.HasEditorialPolicySignal, feature?.HasReviewPolicySignal, feature?.HasFreshnessSignal,
                        feature?.HasTitle, feature?.HasMetaDescription, feature?.HasH1, feature?.HasCanonical, feature?.IsNoIndex, feature?.Https,
                        feature?.WordCount, feature?.LanguageMatchesQuery, feature?.HasPrice, feature?.HasOfferCue, feature?.HasAvailabilityCue,
                        feature?.HasRatingCue, feature?.HasComparisonCue, feature?.PageType ?? "unknown", feature?.PageTypeConfidence ?? 0d
                    ]);
                }
            }
        }
        return rows.OrderBy(r => r[0]?.ToString(), StringComparer.OrdinalIgnoreCase).ThenBy(r => r[1]?.ToString(), StringComparer.OrdinalIgnoreCase).ThenBy(r => r[2]?.ToString(), StringComparer.OrdinalIgnoreCase).ThenBy(r => r[7] is int i ? i : int.MaxValue).ThenBy(r => r[4]?.ToString(), StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static List<object?[]> BuildOverlapRows(IReadOnlyList<UrlObservation> observations)
    {
        var rows = new List<object?[]>();
        foreach (var group in observations.GroupBy(o => Key(o.QueryId, o.Lang), StringComparer.OrdinalIgnoreCase))
        {
            var queryId = Part(group.Key, 0);
            var lang = Part(group.Key, 1);
            var systems = group.GroupBy(o => o.SystemId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(x => Norm(x.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).ToHashSet(StringComparer.OrdinalIgnoreCase), StringComparer.OrdinalIgnoreCase);
            var ids = systems.Keys.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
            for (var i = 0; i < ids.Count; i++)
            {
                for (var j = i + 1; j < ids.Count; j++)
                {
                    var a = systems[ids[i]];
                    var b = systems[ids[j]];
                    var inter = a.Intersect(b, StringComparer.OrdinalIgnoreCase).Count();
                    var union = a.Union(b, StringComparer.OrdinalIgnoreCase).Count();
                    rows.Add([queryId, lang, ids[i], ids[j], a.Count, b.Count, inter, union, union == 0 ? 0d : (double)inter / union, Math.Min(a.Count, b.Count) == 0 ? 0d : (double)inter / Math.Min(a.Count, b.Count)]);
                }
            }
        }
        return rows;
    }

    private static List<object?[]> BuildDiversityRows(IReadOnlyList<UrlObservation> observations)
    {
        var rows = new List<object?[]>();
        foreach (var group in observations.GroupBy(o => Key(o.QueryId, o.Lang, o.SystemId), StringComparer.OrdinalIgnoreCase))
        {
            var queryId = Part(group.Key, 0);
            var lang = Part(group.Key, 1);
            var systemId = Part(group.Key, 2);
            var domains = group.Where(o => !string.IsNullOrWhiteSpace(o.Domain)).GroupBy(o => o.Domain, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { Domain = g.Key, Count = g.Count() }).OrderByDescending(x => x.Count).ThenBy(x => x.Domain, StringComparer.OrdinalIgnoreCase).ToList();
            var total = group.Count();
            var topShare = total == 0 ? 0d : (double)(domains.FirstOrDefault()?.Count ?? 0) / total;
            var top3Share = total == 0 ? 0d : (double)domains.Take(3).Sum(x => x.Count) / total;
            var hhi = total == 0 ? 0d : domains.Sum(x => Math.Pow((double)x.Count / total, 2));
            rows.Add([queryId, lang, systemId, GuessClass(systemId), total, domains.Count, domains.FirstOrDefault()?.Domain ?? string.Empty, topShare, top3Share, hhi]);
        }
        return rows;
    }

    private static List<object?[]> BuildLongTailRows(IReadOnlyList<object?[]> rankRows) =>
        rankRows.GroupBy(r => Key(r[0], r[1], r[2], r[3]), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var top10 = g.Count(r => r[6] is int p && p <= 10);
                var longTail = g.Count(r => r[6] is int p && p >= 11 && p <= 20);
                return (object?[])[Part(g.Key, 0), Part(g.Key, 1), Part(g.Key, 2), Part(g.Key, 3), top10, longTail, top10 == 0 ? 0d : (double)longTail / top10];
            }).ToList();

    private static List<object?[]> BuildLanguageRows(IReadOnlyList<object?[]> rankRows, IReadOnlyList<object?[]> diversityRows)
    {
        var diversity = diversityRows.ToDictionary(r => Key(r[0], r[1], r[2]), StringComparer.OrdinalIgnoreCase);
        return rankRows.GroupBy(r => Key(r[1], r[2], r[3]), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var queryGroups = g.GroupBy(r => r[0]?.ToString() ?? string.Empty, StringComparer.OrdinalIgnoreCase).ToList();
                var topShares = queryGroups.Select(q => diversity.TryGetValue(Key(q.Key, Part(g.Key, 0), Part(g.Key, 1)), out var d) ? Convert.ToDouble(d[7] ?? 0d) : 0d).ToList();
                var uniqueDomains = queryGroups.Select(q => diversity.TryGetValue(Key(q.Key, Part(g.Key, 0), Part(g.Key, 1)), out var d) ? Convert.ToDouble(d[5] ?? 0d) : 0d).ToList();
                return (object?[])[Part(g.Key, 0), Part(g.Key, 1), Part(g.Key, 2), queryGroups.Count, g.Count(), g.Average(r => Convert.ToDouble(r[6] ?? 0d)), g.Average(r => Convert.ToDouble(r[12] ?? 0d)), topShares.Count == 0 ? 0d : topShares.Average(), uniqueDomains.Count == 0 ? 0d : uniqueDomains.Average()];
            }).ToList();
    }

    private static List<object?[]> BuildActionableRows(IReadOnlyList<object?[]> rankRows) =>
        rankRows.GroupBy(r => Key(r[1], r[9], r[10], r[11], r[2], r[3], r[40]), StringComparer.OrdinalIgnoreCase)
            .Select(g => (object?[])
            [
                Part(g.Key, 0), Part(g.Key, 1), Part(g.Key, 2), Part(g.Key, 3), Part(g.Key, 4), Part(g.Key, 5), Part(g.Key, 6),
                g.Count(), g.Average(r => Convert.ToDouble(r[12] ?? 0d)), g.Average(r => Rate(r[15])), g.Average(r => Rate(r[26])),
                g.Average(r => Rate(r[19])), g.Average(r => Rate(r[30])), g.Average(r => Rate(r[39])), g.Average(r => Rate(r[35])),
                g.Average(r => Rate(r[38])), g.Average(r => Rate(r[7]))
            ]).ToList();

    private static List<object?[]> BuildPageTypeSummary(IReadOnlyList<object?[]> rankRows) =>
        rankRows.GroupBy(r => Key(r[0], r[1], r[2], r[3], r[40]), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var count = g.Count();
                var systemCount = rankRows.Count(r => Equals(r[0], g.First()[0]) && Equals(r[1], g.First()[1]) && Equals(r[2], g.First()[2]));
                return (object?[])[Part(g.Key, 0), Part(g.Key, 1), Part(g.Key, 2), Part(g.Key, 3), Part(g.Key, 4), count, systemCount == 0 ? 0d : (double)count / systemCount, g.Average(r => Convert.ToDouble(r[6] ?? 0d)), g.Average(r => Convert.ToDouble(r[12] ?? 0d))];
            }).ToList();

    private static List<object?[]> BuildRejectedUrlSummary(IReadOnlyList<RejectedUrlObservationRecord> rejected)
    {
        var total = Math.Max(1, rejected.Count);
        return rejected
            .GroupBy(r => Key(r.SystemId, r.Lang, r.RejectionCategory, r.RejectionReason), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                var domains = g.Select(x => x.Domain).Where(x => !string.IsNullOrWhiteSpace(x)).GroupBy(x => x!, StringComparer.OrdinalIgnoreCase)
                    .OrderByDescending(x => x.Count()).ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Take(3).Select(x => x.Key).ToList();
                return (object?[])[Part(g.Key, 0), Part(g.Key, 1), Part(g.Key, 2), Part(g.Key, 3), g.Count(), Math.Round(g.Count() / (double)total, 4), g.Select(x => x.Domain).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count(), string.Join(", ", domains)];
            }).OrderBy(r => r[0]?.ToString(), StringComparer.OrdinalIgnoreCase).ThenBy(r => r[1]?.ToString(), StringComparer.OrdinalIgnoreCase).ThenByDescending(r => Convert.ToInt32(r[4] ?? 0)).ToList();
    }

    private static List<object?[]> BuildSystemDataQuality(IReadOnlyList<RunJobRecord> jobs, IReadOnlyList<UrlObservation> observations, IReadOnlyList<RejectedUrlObservationRecord> rejected, IReadOnlyList<UrlFeatureRecord> features)
    {
        var rows = new List<object?[]>();
        foreach (var key in jobs.Select(j => Key(j.SystemId, j.Lang)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
        {
            var systemId = Part(key, 0);
            var lang = Part(key, 1);
            var systemJobs = jobs.Where(j => string.Equals(j.SystemId, systemId, StringComparison.OrdinalIgnoreCase) && string.Equals(j.Lang, lang, StringComparison.OrdinalIgnoreCase)).ToList();
            var acceptedUrls = observations.Where(o => string.Equals(o.SystemId, systemId, StringComparison.OrdinalIgnoreCase) && string.Equals(o.Lang, lang, StringComparison.OrdinalIgnoreCase)).ToList();
            var rejectedUrls = rejected.Where(o => string.Equals(o.SystemId, systemId, StringComparison.OrdinalIgnoreCase) && string.Equals(o.Lang, lang, StringComparison.OrdinalIgnoreCase)).ToList();
            var featureUrls = features.Where(f => acceptedUrls.Any(o => string.Equals(o.CanonicalUrl, f.CanonicalUrl, StringComparison.OrdinalIgnoreCase))).ToList();
            var distinctAccepted = acceptedUrls.Select(o => Norm(o.CanonicalUrl)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            var distinctFeatures = featureUrls.Select(f => Norm(f.CanonicalUrl)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            var totalUrls = acceptedUrls.Count + rejectedUrls.Count;
            var rejectionRate = totalUrls == 0 ? 0d : rejectedUrls.Count / (double)totalUrls;
            var extractionArtifactCount = rejectedUrls.Count(r => string.Equals(r.RejectionCategory, "ui_artifact", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "infrastructural_noise", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "unsupported_context", StringComparison.OrdinalIgnoreCase));
            var artifactRate = totalUrls == 0 ? 0d : extractionArtifactCount / (double)totalUrls;
            var featureCoverage = distinctAccepted == 0 ? 0d : distinctFeatures / (double)distinctAccepted;
            var rankAvailability = distinctAccepted == 0 ? 0d : acceptedUrls.Count(o => o.ObservedPosition > 0) / (double)acceptedUrls.Count;
            var pageTypeCompleteness = featureUrls.Count == 0 ? 0d : featureUrls.Count(f => !string.Equals(f.PageType, "unknown", StringComparison.OrdinalIgnoreCase)) / (double)featureUrls.Count;
            var structuredCompleteness = featureUrls.Count == 0 ? 0d : featureUrls.Count(f => !string.IsNullOrWhiteSpace(f.StructuredDataTypesCsv) || !string.IsNullOrWhiteSpace(f.RawFeaturesJson)) / (double)featureUrls.Count;
            var freshnessCompleteness = featureUrls.Count == 0 ? 0d : featureUrls.Count(f => !string.IsNullOrWhiteSpace(f.FreshnessBucket)) / (double)featureUrls.Count;
            var trustCompleteness = featureUrls.Count == 0 ? 0d : featureUrls.Count(f => f.HasAuthorSignal || f.HasAuthorPageSignal || f.HasAboutSignal || f.HasContactSignal || f.HasReferenceSignal || f.HasEditorialPolicySignal || f.HasReviewPolicySignal) / (double)featureUrls.Count;
            rows.Add([systemId, lang, systemJobs.Count, systemJobs.Count(j => j.Status == RunJobStatus.Completed), systemJobs.Count(j => j.Status == RunJobStatus.Failed), acceptedUrls.Count, rejectedUrls.Count, Math.Round(rejectionRate, 4), Math.Round(artifactRate, 4), distinctAccepted, distinctFeatures, Math.Round(featureCoverage, 4), Math.Round(rankAvailability, 4), Math.Round(pageTypeCompleteness, 4), Math.Round(structuredCompleteness, 4), Math.Round(freshnessCompleteness, 4), Math.Round(trustCompleteness, 4), BuildQualityNote(featureCoverage, artifactRate)]);
        }
        return rows;
    }

    private static List<object?[]> BuildSignalsLong(IReadOnlyList<UrlFeatureRecord> features)
    {
        var rows = new List<object?[]>();
        foreach (var f in features)
        {
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "https", f.Https, f.Https ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_title", f.HasTitle, f.HasTitle ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "title_length", f.TitleLength, f.TitleLength);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_meta_description", f.HasMetaDescription, f.HasMetaDescription ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "meta_description_length", f.MetaDescriptionLength, f.MetaDescriptionLength);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_h1", f.HasH1, f.HasH1 ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "h1_count", f.H1Count, f.H1Count);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "h2_count", f.H2Count, f.H2Count);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_canonical", f.HasCanonical, f.HasCanonical ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "is_noindex", f.IsNoIndex, f.IsNoIndex ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_html_lang", f.HasHtmlLang, f.HasHtmlLang ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_structured_data", f.HasStructuredData, f.HasStructuredData ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_schema_product", f.HasSchemaProduct, f.HasSchemaProduct ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_schema_article", f.HasSchemaArticle, f.HasSchemaArticle ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_schema_review", f.HasSchemaReview, f.HasSchemaReview ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_author_signal", f.HasAuthorSignal, f.HasAuthorSignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_author_page_signal", f.HasAuthorPageSignal, f.HasAuthorPageSignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_about_signal", f.HasAboutSignal, f.HasAboutSignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_contact_signal", f.HasContactSignal, f.HasContactSignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_reference_signal", f.HasReferenceSignal, f.HasReferenceSignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_editorial_policy_signal", f.HasEditorialPolicySignal, f.HasEditorialPolicySignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_review_policy_signal", f.HasReviewPolicySignal, f.HasReviewPolicySignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_freshness_signal", f.HasFreshnessSignal, f.HasFreshnessSignal ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "word_count", f.WordCount, f.WordCount);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "language_matches_query", f.LanguageMatchesQuery, f.LanguageMatchesQuery ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_price", f.HasPrice, f.HasPrice ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_offer_cue", f.HasOfferCue, f.HasOfferCue ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_availability_cue", f.HasAvailabilityCue, f.HasAvailabilityCue ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_rating_cue", f.HasRatingCue, f.HasRatingCue ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "has_comparison_cue", f.HasComparisonCue, f.HasComparisonCue ? 1d : 0d);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "page_type_confidence", f.PageTypeConfidence, f.PageTypeConfidence);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "readability_score", f.ReadabilityScore, f.ReadabilityScore);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "topical_coverage_score", f.TopicalCoverageScore, f.TopicalCoverageScore);
            AddSignal(rows, f.RunId, f.JobId, f.CanonicalUrl, "composite_score", f.CompositeScore, f.CompositeScore);
        }
        return rows;
    }

    private static void AddSignal(List<object?[]> rows, Guid runId, Guid jobId, string url, string name, object value, double numeric) => rows.Add([runId, jobId, url, name, value.ToString(), value is bool b ? b : null, numeric, "url_features"]);

    private static List<object?[]> BuildCoverageRows(IReadOnlyList<RunJobRecord> jobs, IReadOnlyList<QuerySpec> queries, IReadOnlyList<UrlObservation> observations, IReadOnlyList<RejectedUrlObservationRecord> rejected, IReadOnlyList<UrlFeatureRecord> features, IReadOnlyList<object?[]> inclusion, IReadOnlyList<object?[]> rank)
    {
        var profile = new AnalysisReadinessProfile();
        var langs = queries.Select(q => q.Lang).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var observedDistinct = observations.Select(o => Norm(o.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var featureDistinct = features.Select(f => Norm(f.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var ratio = observedDistinct == 0 ? 0d : featureDistinct / (double)observedDistinct;
        var failedJobShare = jobs.Count == 0 ? 0d : jobs.Count(j => j.Status == RunJobStatus.Failed) / (double)jobs.Count;
        var totalUrls = observations.Count + rejected.Count;
        var rejectionRate = totalUrls == 0 ? 0d : rejected.Count / (double)totalUrls;
        var extractionArtifactRate = totalUrls == 0 ? 0d : rejected.Count(r => string.Equals(r.RejectionCategory, "ui_artifact", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "infrastructural_noise", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "unsupported_context", StringComparison.OrdinalIgnoreCase)) / (double)totalUrls;
        var structuredCompleteness = featureDistinct == 0 ? 0d : features.Count(f => !string.IsNullOrWhiteSpace(f.StructuredDataTypesCsv) || !string.IsNullOrWhiteSpace(f.RawFeaturesJson)) / (double)features.Count;
        var freshnessCompleteness = features.Count == 0 ? 0d : features.Count(f => !string.IsNullOrWhiteSpace(f.FreshnessBucket)) / (double)features.Count;
        var trustCompleteness = features.Count == 0 ? 0d : features.Count(f => f.HasAuthorSignal || f.HasAuthorPageSignal || f.HasAboutSignal || f.HasContactSignal || f.HasReferenceSignal || f.HasEditorialPolicySignal || f.HasReviewPolicySignal) / (double)features.Count;
        return
        [
            ["jobs_total", jobs.Count, "ok", "Run jobs loaded"],
            ["failed_job_share", Math.Round(failedJobShare, 4), failedJobShare <= profile.FailedJobShareThreshold ? "ok" : "caution", "Share of failed jobs in the run"],
            ["queries_total", queries.Count, queries.Count > 0 ? "ok" : "missing", "Queries loaded from config snapshot"],
            ["languages_total", langs, langs >= 2 ? "ok" : "warning", "Two or more languages required for language comparison"],
            ["url_observations_total", observations.Count, observations.Count > 0 ? "ok" : "missing", "Observed URLs captured"],
            ["rejected_urls_total", rejected.Count, "ok", "Rejected URLs captured for auditability"],
            ["rejection_rate", Math.Round(rejectionRate, 4), rejectionRate <= 0.25 ? "ok" : "caution", "Rejected URLs divided by all captured URL candidates"],
            ["extraction_artifact_rate", Math.Round(extractionArtifactRate, 4), extractionArtifactRate <= profile.ExtractionArtifactRateThreshold ? "ok" : "caution", "Share of rejected URLs due to UI/infrastructure/unsupported extraction contexts"],
            ["url_features_total", features.Count, features.Count > 0 ? "ok" : "warning", "Expanded page features available"],
            ["feature_coverage_ratio", Math.Round(ratio, 4), ratio >= profile.InclusionFeatureCoverageThreshold ? "ok" : "caution", "Distinct feature rows divided by distinct observed URLs"],
            ["structured_data_completeness", Math.Round(structuredCompleteness, 4), structuredCompleteness >= profile.StructuredDataCompletenessThreshold ? "ok" : "caution", "Structured data fields available across feature rows"],
            ["freshness_completeness", Math.Round(freshnessCompleteness, 4), freshnessCompleteness >= profile.FreshnessCompletenessThreshold ? "ok" : "caution", "Freshness fields available across feature rows"],
            ["trust_signal_completeness", Math.Round(trustCompleteness, 4), trustCompleteness >= profile.TrustSignalCompletenessThreshold ? "ok" : "caution", "Trust/author/editorial cues available across feature rows"],
            ["model_inclusion_rows", inclusion.Count, inclusion.Count > 0 ? "ok" : "missing", "Candidate-universe rows available"],
            ["model_rank_rows", rank.Count, rank.Count > 0 ? "ok" : "warning", "Rows with inclusion and rank"],
            ["descriptive_suitability", observations.Count > 0 ? "Suitable for descriptive comparison" : "Insufficient observations", observations.Count > 0 ? "ok" : "missing", "Descriptive overlap/diversity interpretation status"],
            ["signal_inference_caution", BuildSignalCaution(ratio, extractionArtifactRate, failedJobShare), "caution", "Signal-level inference guidance"],
            ["usable_inclusion_models", inclusion.Count > 0 && features.Count > 0 && ratio >= profile.InclusionFeatureCoverageThreshold, inclusion.Count > 0 && features.Count > 0 && ratio >= profile.InclusionFeatureCoverageThreshold ? "ok" : "caution", "Sufficient for inclusion model export"],
            ["usable_rank_models", rank.Count > 0 && features.Count > 0 && ratio >= profile.RankFeatureCoverageThreshold, rank.Count > 0 && features.Count > 0 && ratio >= profile.RankFeatureCoverageThreshold ? "ok" : "caution", "Sufficient for rank model export"],
            ["usable_language_comparison", langs >= 2, langs >= 2 ? "ok" : "warning", "Supports EN/PT comparison"],
            ["usable_actionable_signal_analysis", queries.Any(q => !string.IsNullOrWhiteSpace(q.AdUseCase)), "ok", "Query taxonomy available for RQ4"]
        ];
    }

    private static List<object?[]> BuildChapterRows(RunRecord run, IReadOnlyList<RunJobRecord> jobs, IReadOnlyList<QuerySpec> queries, IReadOnlyList<UrlObservation> observations, IReadOnlyList<RejectedUrlObservationRecord> rejected, IReadOnlyList<object?[]> inclusion, IReadOnlyList<object?[]> overlap, IReadOnlyList<object?[]> diversity, IReadOnlyList<object?[]> language)
    {
        var included = inclusion.Where(r => r[6] is true).ToList();
        return
        [
            ["Study Scope", "Run ID", run.Id, "Primary chapter export target"],
            ["Study Scope", "Queries", queries.Count, "Distinct queries from run snapshot"],
            ["Study Scope", "Languages", string.Join(", ", queries.Select(q => q.Lang).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)), "Languages represented in the run"],
            ["Study Scope", "Jobs", jobs.Count, "Scheduled jobs in this run"],
            ["Study Scope", "Failed jobs", jobs.Count(j => j.Status == RunJobStatus.Failed), "Jobs that should be replayed or backfilled before stronger inference"],
            ["Study Scope", "Rejected URLs", rejected.Count, "Excluded URLs retained for auditability"],
            ["RQ1 Inclusion", "Candidate-universe rows", inclusion.Count, "Rows available for inclusion modeling"],
            ["RQ1 Inclusion", "Included top-20 rows", included.Count, "Positive inclusion rows"],
            ["RQ1 Inclusion", "Mean composite score of included rows", Math.Round(included.Count == 0 ? 0d : included.Average(r => Convert.ToDouble(r[16] ?? 0d)), 4), "SEO association baseline"],
            ["RQ2 Rank", "Rows with rank", inclusion.Count(r => r[7] is not null), "Rows usable for conditional rank analysis"],
            ["RQ2 Rank", "Top-10 share", Math.Round(included.Count == 0 ? 0d : included.Count(r => r[8] is true) / (double)included.Count, 4), "Share of included rows in positions 1-10"],
            ["RQ3 Language", "Language comparison rows", language.Count, "Aggregated system-language summaries"],
            ["RQ3 Language", "Mean Jaccard overlap", Math.Round(overlap.Count == 0 ? 0d : overlap.Average(r => Convert.ToDouble(r[8] ?? 0d)), 4), "Average pairwise overlap across systems"],
            ["RQ4 Actionable", "Mean top domain share", Math.Round(diversity.Count == 0 ? 0d : diversity.Average(r => Convert.ToDouble(r[7] ?? 0d)), 4), "Brand/domain concentration indicator"],
            ["RQ4 Actionable", "Distinct observed URLs", observations.Select(o => Norm(o.CanonicalUrl)).Distinct(StringComparer.OrdinalIgnoreCase).Count(), "Raw URL coverage"]
        ];
    }

    private static List<object?[]> BuildFigureRows() =>
    [
        ["Fig1", "System overlap heatmap", "Overlap_By_Query", "system pair", "jaccard", "Pairwise overlap by query and language"],
        ["Fig2", "Feature prevalence by system", "Actionable_Signals", "system_id", "structured_data_rate", "Structured data prevalence across systems"],
        ["Fig3", "Language comparison", "Language_Comparison", "lang", "avg_composite_score", "Average composite score by language"],
        ["Fig4", "Long-tail lift", "LongTail_Lift", "system_id", "long_tail_ratio", "Positions 11-20 relative to top 10"],
        ["Fig5", "Domain concentration", "Domain_Diversity", "system_id", "top_domain_share", "Top domain share by system"],
        ["Fig6", "Page type ecology", "PageType_Summary", "page_type", "share", "Accepted page-type shares by system"]
    ];

    private static List<object?[]> BuildSummary(RunRecord run, IReadOnlyList<RunJobRecord> jobs, IReadOnlyList<QuerySpec> queries, IReadOnlyList<UrlObservation> observations, IReadOnlyList<RejectedUrlObservationRecord> rejected, IReadOnlyList<UrlFeatureRecord> features, IReadOnlyList<object?[]> overlap, IReadOnlyList<object?[]> readiness) =>
    [
        ["run_id", run.Id],
        ["project_id", run.ProjectId],
        ["jobs", jobs.Count],
        ["failed_jobs", jobs.Count(j => j.Status == RunJobStatus.Failed)],
        ["queries", queries.Count],
        ["languages", queries.Select(q => q.Lang).Distinct(StringComparer.OrdinalIgnoreCase).Count()],
        ["url_observations", observations.Count],
        ["rejected_urls", rejected.Count],
        ["extraction_artifact_rate", Math.Round((observations.Count + rejected.Count) == 0 ? 0d : rejected.Count(r => string.Equals(r.RejectionCategory, "ui_artifact", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "infrastructural_noise", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "unsupported_context", StringComparison.OrdinalIgnoreCase)) / (double)(observations.Count + rejected.Count), 4)],
        ["distinct_urls", observations.Select(o => Norm(o.CanonicalUrl)).Distinct(StringComparer.OrdinalIgnoreCase).Count()],
        ["url_features", features.Count],
        ["feature_coverage_ratio", Math.Round(observations.Select(o => Norm(o.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 0 ? 0d : features.Select(f => Norm(f.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count() / (double)observations.Select(o => Norm(o.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count(), 4)],
        ["mean_jaccard_overlap", Math.Round(overlap.Count == 0 ? 0d : overlap.Average(r => Convert.ToDouble(r[8] ?? 0d)), 4)],
        ["overlap_diversity_ready", readiness.FirstOrDefault(r => string.Equals(r[0]?.ToString(), "overlap_diversity_ready", StringComparison.OrdinalIgnoreCase))?[1] ?? false],
        ["basic_structural_seo_ready", readiness.FirstOrDefault(r => string.Equals(r[0]?.ToString(), "basic_structural_seo_ready", StringComparison.OrdinalIgnoreCase))?[1] ?? false],
        ["structured_data_analysis_ready", readiness.FirstOrDefault(r => string.Equals(r[0]?.ToString(), "structured_data_analysis_ready", StringComparison.OrdinalIgnoreCase))?[1] ?? false],
        ["freshness_analysis_ready", readiness.FirstOrDefault(r => string.Equals(r[0]?.ToString(), "freshness_analysis_ready", StringComparison.OrdinalIgnoreCase))?[1] ?? false],
        ["trust_signal_analysis_ready", readiness.FirstOrDefault(r => string.Equals(r[0]?.ToString(), "trust_signal_analysis_ready", StringComparison.OrdinalIgnoreCase))?[1] ?? false]
    ];

    private static void WriteNotesSheet(IXLWorksheet ws, RunRecord run, int jobs, int queries, int observations, int features)
    {
        var lines = new[]
        {
            "Study export methodology", "",
            "This workbook is a chapter-ready export for AI vs SERP retrieval studies.",
            "Model_Inclusion is the candidate-universe table used for Inclusion@20 analysis.",
            "Model_Rank is the included-only table used for rank-position analysis.",
            "Accepted_Universe_Definition documents URL acceptance, citation eligibility, and ranking rules.",
            "Overlap_By_Query, Domain_Diversity, LongTail_Lift, Language_Comparison, Actionable_Signals, and PageType_Summary support chapter tables and figures.", "",
            $"Run ID: {run.Id}", $"Project ID: {run.ProjectId}", $"Run status: {run.Status}", $"Jobs: {jobs}", $"Queries: {queries}", $"Observed URLs: {observations}", $"Feature rows: {features}", "",
            "Rejected URLs are retained in Raw_Rejected_Urls and Rejected_Url_Summary for auditability.",
            "Missing values should be treated as not collected, not as zero."
        };
        for (var i = 0; i < lines.Length; i++) ws.Cell(i + 1, 1).Value = lines[i];
        ws.Column(1).Width = 120;
        ws.Style.Alignment.WrapText = true;
    }

    private static void WriteDefinitionsSheet(IXLWorksheet ws) =>
        WriteTable(ws, "Definitions", ["term", "definition"],
        [
            ["IncludedTop20", "Binary outcome indicating whether a URL appears in the observed top-20 set for a given system, query, and language."],
            ["ObservedPosition", "Observed rank position after normalization and deduplication. Lower is better."],
            ["OverlapAt20", "Intersection divided by the smaller of the two compared top-20 sets."],
            ["Jaccard", "Intersection divided by union for two system URL sets for the same query and language."],
            ["TopDomainShare", "Share of observed URLs in a system/query/language cell belonging to the most frequent domain."],
            ["HHI", "Herfindahl-Hirschman concentration index computed from domain shares."],
            ["LongTailRatio", "URLs in positions 11-20 divided by URLs in positions 1-10."],
            ["CompositeScore", "Current offline SEO composite score computed from the implemented analyzer."],
            ["Actionable_Signals", "Aggregated feature prevalence and score summaries grouped by language, intent, use case, system, and page type."],
            ["Rejected_Url_Summary", "Audit summary of excluded URLs and why they were removed from the accepted study universe."],
            ["PageType", "Heuristic/schema-derived classification of the surfaced page ecology for a URL."],
            ["Signal_Readiness", "Claim-scoped caution/readiness guidance for chapter writing."]
        ]);

    private static void WriteUniverseDefinitionSheet(IXLWorksheet ws)
    {
        var lines = new[]
        {
            "Accepted study universe definition",
            "",
            "Accepted URLs are normalized, unwrapped, filtered, deduplicated, and then ranked after filtering.",
            "Search wrapper URLs are unwrapped to their final destinations when possible.",
            "Rejected URL categories include infrastructural_noise, ui_artifact, intermediary_wrapper, asset_resource, out_of_scope_page, duplicate, and unsupported_context.",
            "LLM citation eligibility is system-aware. Eligible contexts include response-body, response-inline-link, and system-specific citation/source panels or cards.",
            "Accepted ranks reflect only URLs retained in the study universe. Rejected URLs do not consume accepted positions.",
            "Recognized page types include retailer_product, retailer_category, editorial_review_listicle, brand_homepage, brand_product, marketplace_product, marketplace_category, forum_ugc, news_article, support_help, generic_article, other, and unknown.",
            "Feature families currently extracted include structured data, freshness, author/trust cues, on-page semantics, commercial markers, and page-type classification."
        };
        for (var i = 0; i < lines.Length; i++) ws.Cell(i + 1, 1).Value = lines[i];
        ws.Column(1).Width = 140;
        ws.Style.Alignment.WrapText = true;
    }

    private static void WriteTable(IXLWorksheet ws, string tableName, IReadOnlyList<string> headers, IEnumerable<object?[]> rows)
    {
        for (var i = 0; i < headers.Count; i++)
        {
            ws.Cell(1, i + 1).Value = headers[i];
            ws.Cell(1, i + 1).Style.Font.Bold = true;
            ws.Cell(1, i + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#EFEAFE");
        }
        var rowIndex = 2;
        foreach (var row in rows)
        {
            for (var i = 0; i < headers.Count; i++) ws.Cell(rowIndex, i + 1).Value = XLCellValue.FromObject(i < row.Length ? row[i] : null);
            rowIndex++;
        }
        var last = Math.Max(rowIndex - 1, 1);
        ws.Range(1, 1, last, headers.Count).CreateTable(tableName);
        ws.Columns().AdjustToContents();
        ws.SheetView.FreezeRows(1);
    }

    private static async Task<IReadOnlyList<QuerySpec>> LoadQueriesAsync(string configPath, CancellationToken ct)
    {
        if (!File.Exists(configPath)) return [];
        var json = await File.ReadAllTextAsync(configPath, ct);
        return JsonSerializer.Deserialize<ProjectDefinition>(json)?.Queries ?? [];
    }

    private static string GuessClass(string systemId) => systemId.Contains("serp", StringComparison.OrdinalIgnoreCase) || systemId.Contains("google", StringComparison.OrdinalIgnoreCase) || systemId.Contains("bing", StringComparison.OrdinalIgnoreCase) || systemId.Contains("yahoo", StringComparison.OrdinalIgnoreCase) || systemId.Contains("duckduckgo", StringComparison.OrdinalIgnoreCase) ? "SERP" : "LLM";
    private static string Norm(string? url) => url?.Trim() ?? string.Empty;
    private static string DomainOf(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.Host : string.Empty;
    private static string Key(params object?[] parts) => string.Join('\u001F', parts.Select(p => p?.ToString() ?? string.Empty));
    private static string Part(string key, int index) => key.Split('\u001F')[index];
    private static double Rate(object? value) => value is true ? 1d : 0d;
    private static string BuildQualityNote(double featureCoverage, double artifactRate)
        => featureCoverage < 0.85
            ? "Caution: feature coverage below target threshold."
            : artifactRate > 0.10
                ? "Caution: extraction artifact rate above target threshold."
                : "Suitable for descriptive comparison; use care for stronger signal inference.";

    private static string BuildSignalCaution(double featureCoverage, double artifactRate, double failedJobShare)
    {
        if (featureCoverage < 0.85)
        {
            return "Caution: structural-signal coverage below target threshold.";
        }

        if (artifactRate > 0.10)
        {
            return "Caution: extraction artifact rate remains above target threshold.";
        }

        if (failedJobShare > 0.05)
        {
            return "Caution: failed jobs should be replayed before stronger inference.";
        }

        return "Suitable for signal-level inference with normal caution.";
    }

    private static List<object?[]> BuildSignalReadiness(IReadOnlyList<RunJobRecord> jobs, IReadOnlyList<QuerySpec> queries, IReadOnlyList<UrlObservation> observations, IReadOnlyList<RejectedUrlObservationRecord> rejected, IReadOnlyList<UrlFeatureRecord> features, IReadOnlyList<object?[]> rank)
    {
        var profile = new AnalysisReadinessProfile();
        var distinctObserved = observations.Select(o => Norm(o.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var distinctFeature = features.Select(f => Norm(f.CanonicalUrl)).Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var featureCoverage = distinctObserved == 0 ? 0d : distinctFeature / (double)distinctObserved;
        var totalUrls = observations.Count + rejected.Count;
        var artifactRate = totalUrls == 0 ? 0d : rejected.Count(r => string.Equals(r.RejectionCategory, "ui_artifact", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "infrastructural_noise", StringComparison.OrdinalIgnoreCase) || string.Equals(r.RejectionCategory, "unsupported_context", StringComparison.OrdinalIgnoreCase)) / (double)totalUrls;
        var structuredCompleteness = features.Count == 0 ? 0d : features.Count(f => !string.IsNullOrWhiteSpace(f.StructuredDataTypesCsv) || f.HasSchemaProduct || f.HasSchemaArticle || f.HasSchemaReview) / (double)features.Count;
        var freshnessCompleteness = features.Count == 0 ? 0d : features.Count(f => !string.IsNullOrWhiteSpace(f.FreshnessBucket)) / (double)features.Count;
        var trustCompleteness = features.Count == 0 ? 0d : features.Count(f => f.HasAuthorSignal || f.HasAuthorPageSignal || f.HasAboutSignal || f.HasContactSignal || f.HasReferenceSignal || f.HasEditorialPolicySignal || f.HasReviewPolicySignal) / (double)features.Count;
        var pageTypeCompleteness = features.Count == 0 ? 0d : features.Count(f => !string.Equals(f.PageType, "unknown", StringComparison.OrdinalIgnoreCase)) / (double)features.Count;
        var languageCoverage = queries.Count == 0 ? 0d : queries.Select(q => q.Lang).Distinct(StringComparer.OrdinalIgnoreCase).Count() >= 2 ? 1d : 0d;
        var failedJobShare = jobs.Count == 0 ? 0d : jobs.Count(j => j.Status == RunJobStatus.Failed) / (double)jobs.Count;
        var rankAvailability = observations.Count == 0 ? 0d : rank.Count / (double)observations.Count;
        return
        [
            ["overlap_diversity_ready", observations.Count > 0, observations.Count > 0 ? "Suitable for descriptive comparison." : "Caution: no observed URLs available."],
            ["page_type_comparison_ready", pageTypeCompleteness >= profile.PageTypeCompletenessThreshold, pageTypeCompleteness >= profile.PageTypeCompletenessThreshold ? "Page-type comparison is sufficiently complete." : "Caution: page-type completeness below target threshold."],
            ["basic_structural_seo_ready", featureCoverage >= profile.InclusionFeatureCoverageThreshold && failedJobShare <= profile.FailedJobShareThreshold, featureCoverage >= profile.InclusionFeatureCoverageThreshold ? "Structural SEO coverage is adequate." : "Caution: structural-signal coverage below target threshold."],
            ["structured_data_analysis_ready", structuredCompleteness >= profile.StructuredDataCompletenessThreshold, structuredCompleteness >= profile.StructuredDataCompletenessThreshold ? "Structured-data fields are sufficiently complete." : "Caution: structured-data metrics incomplete for some systems."],
            ["freshness_analysis_ready", freshnessCompleteness >= profile.FreshnessCompletenessThreshold, freshnessCompleteness >= profile.FreshnessCompletenessThreshold ? "Freshness metrics are sufficiently complete." : "Caution: freshness metrics incomplete for this export."],
            ["trust_signal_analysis_ready", trustCompleteness >= profile.TrustSignalCompletenessThreshold, trustCompleteness >= profile.TrustSignalCompletenessThreshold ? "Trust/author signals are sufficiently complete." : "Caution: trust-signal completeness below target threshold."],
            ["language_comparison_ready", languageCoverage >= profile.LanguageCoverageThreshold, languageCoverage >= profile.LanguageCoverageThreshold ? "Both language strata are present." : "Caution: insufficient bilingual coverage."],
            ["rank_model_ready", rankAvailability >= profile.RankAvailabilityThreshold && featureCoverage >= profile.RankFeatureCoverageThreshold && artifactRate <= profile.ExtractionArtifactRateThreshold, rankAvailability >= profile.RankAvailabilityThreshold ? "Rank model table is populated." : "Caution: rank availability below target threshold."]
        ];
    }

    private sealed class InclusionRow(object?[] values)
    {
        public object?[] ToArray() => values;
        public object?[] ToRankArray() => [values[0], values[1], values[2], values[3], values[4], values[5], values[7], values[8], values[9], values[10], values[11], values[12], values[16], values[17], values[18], values[19], values[20], values[21], values[22], values[23], values[24], values[25], values[26], values[27], values[28], values[29], values[30], values[31], values[32], values[33], values[34], values[35], values[36], values[37], values[38], values[39], values[40], values[41], values[42], values[43], values[44], values[45]];
    }
}
