using System.Text.RegularExpressions;
using App.Core.Contracts;

namespace App.Core.Services;

public sealed class StudyUrlFilterService
{
    private static readonly HashSet<string> AssetExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".css", ".js", ".mjs", ".json", ".xml", ".svg", ".png", ".jpg", ".jpeg", ".gif", ".webp",
        ".ico", ".woff", ".woff2", ".ttf", ".map", ".mp4", ".webm", ".mp3"
    };

    private static readonly string[] OutOfScopeSegments =
    [
        "login", "signin", "signup", "account", "accounts", "auth", "oauth", "session", "checkout",
        "cart", "support", "help", "settings", "preferences", "privacy", "terms", "consent"
    ];

    private static readonly string[] UiArtifactSegments =
    [
        "_next", "static", "assets", "cdn-cgi", "manifest", "favicon", "widget", "embed", "share",
        "intent", "toolbar", "chrome", "suggestion", "panel", "footer"
    ];

    public IReadOnlyList<AcceptedStudyUrl> FilterAcceptedUrls(IEnumerable<CandidateExtractedUrl> candidates, string systemId)
    {
        var accepted = new List<AcceptedStudyUrl>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates.OrderBy(c => c.SourceSequence))
        {
            var result = Classify(candidate, systemId);
            if (result.Accepted is null)
            {
                continue;
            }

            if (!seen.Add(result.Accepted.CanonicalUrl))
            {
                continue;
            }

            accepted.Add(result.Accepted);
        }

        return accepted;
    }

    public IReadOnlyList<RejectedStudyUrl> FilterRejectedUrls(IEnumerable<CandidateExtractedUrl> candidates, string systemId)
    {
        var rejected = new List<RejectedStudyUrl>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in candidates.OrderBy(c => c.SourceSequence))
        {
            var result = Classify(candidate, systemId);
            if (result.Rejected is null)
            {
                continue;
            }

            var key = $"{result.Rejected.CanonicalUrl}|{result.Rejected.RawUrl}|{result.Rejected.RejectionCategory}|{result.Rejected.SourceContext}";
            if (!seen.Add(key))
            {
                continue;
            }

            rejected.Add(result.Rejected);
        }

        return rejected;
    }

    private (AcceptedStudyUrl? Accepted, RejectedStudyUrl? Rejected) Classify(CandidateExtractedUrl candidate, string systemId)
    {
        var normalized = ExtractionResultLinkParser.NormalizeForStudy(candidate.RawUrl, systemId);
        if (normalized is null)
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, null, null, "infrastructural_noise", "Could not normalize URL.", candidate.SourceContext));
        }

        if (!IsCitationEligible(systemId, candidate.SourceContext))
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, "unsupported_context", $"Context '{candidate.SourceContext}' is not citation-eligible for {systemId}.", candidate.SourceContext));
        }

        if (!Uri.TryCreate(normalized.CanonicalUrl, UriKind.Absolute, out var uri))
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, "infrastructural_noise", "Canonical URL is not a valid absolute URI.", candidate.SourceContext));
        }

        var extension = Path.GetExtension(uri.AbsolutePath);
        if (!string.IsNullOrWhiteSpace(extension) && AssetExtensions.Contains(extension))
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, "asset_resource", $"Rejected asset/resource extension '{extension}'.", candidate.SourceContext));
        }

        var path = uri.AbsolutePath.ToLowerInvariant();
        if (OutOfScopeSegments.Any(segment => path.Contains($"/{segment}", StringComparison.OrdinalIgnoreCase)))
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, "out_of_scope_page", "URL path is an account/auth/support/settings-style route.", candidate.SourceContext));
        }

        if (UiArtifactSegments.Any(segment => path.Contains(segment, StringComparison.OrdinalIgnoreCase)))
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, "ui_artifact", "URL path appears to be UI/application shell infrastructure.", candidate.SourceContext));
        }

        if (LooksLikeSearchWrapper(uri))
        {
            return (null, new RejectedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, "intermediary_wrapper", "URL appears to be an intermediary/search wrapper.", candidate.SourceContext));
        }

        var acceptedClass = ClassifyAcceptedUri(uri);
        return (new AcceptedStudyUrl(candidate.RawUrl, normalized.CanonicalUrl, normalized.Domain, acceptedClass, candidate.SourceContext), null);
    }

    private static bool LooksLikeSearchWrapper(Uri uri)
    {
        if (uri.Host.Contains("google.", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Contains("bing.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Contains("duckduckgo.com", StringComparison.OrdinalIgnoreCase) ||
            uri.Host.Contains("yahoo.com", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var path = uri.AbsolutePath.ToLowerInvariant();
        return path.Contains("/search", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/url", StringComparison.OrdinalIgnoreCase) ||
               path.Contains("/redirect", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsCitationEligible(string systemId, string sourceContext)
    {
        string[] allowed = systemId.Trim().ToLowerInvariant() switch
        {
            "chatgpt" => ["response-body", "response-citation", "source-panel", "response-inline-link", "serp-result"],
            "gemini" => ["response-body", "response-citation", "source-card", "response-inline-link", "serp-result"],
            "claude" => ["response-body", "response-inline-link", "serp-result"],
            "grok" => ["response-body", "response-citation", "source-card", "response-inline-link", "serp-result"],
            _ => ["response-body", "response-citation", "response-inline-link", "source-card", "source-panel", "serp-result"]
        };

        return allowed.Contains(sourceContext, StringComparer.OrdinalIgnoreCase);
    }

    private static string ClassifyAcceptedUri(Uri uri)
    {
        var path = uri.AbsolutePath.Trim('/').ToLowerInvariant();
        var host = uri.Host.ToLowerInvariant();

        if (Regex.IsMatch(path, @"\b(product|dp|sku|item|p)\b", RegexOptions.IgnoreCase))
        {
            return "product";
        }

        if (Regex.IsMatch(path, @"\b(best|top|review|reviews|compare|comparison|vs)\b", RegexOptions.IgnoreCase))
        {
            return "article_review";
        }

        if (Regex.IsMatch(path, @"\b(category|shop|collection|headphones|chairs|vacuum|camera|protein|security)\b", RegexOptions.IgnoreCase))
        {
            return "category";
        }

        if (string.IsNullOrWhiteSpace(path))
        {
            return "homepage";
        }

        if (host.Contains("amazon.") || host.Contains("bestbuy.") || host.Contains("walmart.") || host.Contains("fnac.") || host.Contains("worten.") || host.Contains("ikea."))
        {
            return "retailer";
        }

        return "document";
    }
}
