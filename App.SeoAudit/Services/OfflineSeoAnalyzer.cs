using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using App.Core.Contracts;
using App.Core.Services;

namespace App.SeoAudit.Services;

public sealed class OfflineSeoAnalyzer
{
    public SeoAuditResult Analyze(string url, string html, SeoWeights weights)
    {
        var features = AnalyzeFeatures(url, html, weights);
        return new SeoAuditResult(features.FinalUrl, features.CompositeScore, features.Signals);
    }

    public UrlFeatureExtraction AnalyzeFeatures(string url, string html, SeoWeights weights, string? queryText = null)
    {
        var normalized = ExtractionResultLinkParser.NormalizeForStudy(url, url);
        var finalUrl = normalized?.CanonicalUrl ?? url;
        var title = MatchValue(html, "<title[^>]*>(.*?)</title>");
        var metaDescription = MatchValue(html, "<meta[^>]*name=[\"']description[\"'][^>]*content=[\"'](.*?)[\"']");
        var h1Matches = Regex.Matches(html, "<h1[^>]*>(.*?)</h1>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var h2Matches = Regex.Matches(html, "<h2[^>]*>(.*?)</h2>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var h3Matches = Regex.Matches(html, "<h3[^>]*>(.*?)</h3>", RegexOptions.IgnoreCase | RegexOptions.Singleline);
        var canonical = MatchValue(html, "<link[^>]*rel=[\"']canonical[\"'][^>]*href=[\"'](.*?)[\"']");
        var hasRobotsNoIndex = Regex.IsMatch(html, "<meta[^>]*name=[\"']robots[\"'][^>]*content=[\"'][^\"']*noindex", RegexOptions.IgnoreCase);
        var htmlLang = MatchValue(html, "<html[^>]*lang=[\"'](.*?)[\"']");
        var text = StripTags(html);
        var normalizedText = text.ToLowerInvariant();

        var structuredTypes = ExtractStructuredDataTypes(html);
        var hasSchemaProduct = structuredTypes.Any(t => string.Equals(t, "Product", StringComparison.OrdinalIgnoreCase));
        var hasSchemaArticle = structuredTypes.Any(t => t.Contains("Article", StringComparison.OrdinalIgnoreCase));
        var hasSchemaReview = structuredTypes.Any(t => string.Equals(t, "Review", StringComparison.OrdinalIgnoreCase));
        var hasSchemaFaqPage = structuredTypes.Any(t => string.Equals(t, "FAQPage", StringComparison.OrdinalIgnoreCase));
        var hasSchemaBreadcrumbList = structuredTypes.Any(t => string.Equals(t, "BreadcrumbList", StringComparison.OrdinalIgnoreCase));
        var hasSchemaOrganization = structuredTypes.Any(t => string.Equals(t, "Organization", StringComparison.OrdinalIgnoreCase));
        var hasSchemaLocalBusiness = structuredTypes.Any(t => string.Equals(t, "LocalBusiness", StringComparison.OrdinalIgnoreCase));
        var hasSchemaOffer = structuredTypes.Any(t => string.Equals(t, "Offer", StringComparison.OrdinalIgnoreCase));
        var bylineSignal = Regex.IsMatch(html, @"\b(byline|written by|by\s+[A-Z][a-z]+)\b", RegexOptions.IgnoreCase);
        var authorNameSignal = Regex.IsMatch(html, @"\b(author|written by|reviewed by)\b", RegexOptions.IgnoreCase);
        var authorSignal = bylineSignal || authorNameSignal;
        var authorPageSignal = Regex.IsMatch(html, "href=[\"'][^\"']*(author|writers|team)[^\"']*[\"']", RegexOptions.IgnoreCase);
        var aboutSignal = Regex.IsMatch(html, "href=[\"'][^\"']*about[^\"']*[\"']", RegexOptions.IgnoreCase);
        var contactSignal = Regex.IsMatch(html, "href=[\"'][^\"']*(contact|support)[^\"']*[\"']", RegexOptions.IgnoreCase);
        var referenceSignal = Regex.IsMatch(html, "<(cite|blockquote)\\b|references|sources", RegexOptions.IgnoreCase);
        var editorialPolicySignal = Regex.IsMatch(html, "editorial policy|how we test|methodology", RegexOptions.IgnoreCase);
        var reviewPolicySignal = Regex.IsMatch(html, "review policy|reviewed by|fact check", RegexOptions.IgnoreCase);
        var publishedAt = ParsePublishedAt(html);
        var updatedAt = ParseUpdatedAt(html);
        var freshnessSignal = updatedAt is not null || publishedAt is not null;
        var referenceTime = updatedAt ?? publishedAt;
        double? ageInDays = referenceTime is null ? null : Math.Round((DateTimeOffset.UtcNow - referenceTime.Value).TotalDays, 2);
        var freshnessBucket = ageInDays is null ? "unknown" :
            ageInDays <= 30 ? "0-30" :
            ageInDays <= 90 ? "31-90" :
            ageInDays <= 365 ? "91-365" : "366+";
        var readability = ComputeReadabilityScore(html);
        var topicalCoverage = ComputeTopicalCoverageScore(html, queryText);
        var wordCount = CountWords(text);
        var (internalLinks, outboundLinks) = CountLinks(html, normalized?.Domain ?? TryGetDomain(finalUrl));
        var headingStructureScore = ComputeHeadingStructureScore(h1Matches.Count, h2Matches.Count, h3Matches.Count);
        var languageMatchesQuery = LanguageMatchesQuery(htmlLang, queryText);
        var queryInTitle = ContainsQueryTerms(title, queryText);
        var queryInH1 = ContainsQueryTerms(string.Join(" ", h1Matches.Select(m => StripTags(m.Groups[1].Value))), queryText);
        var queryCoverageBody = ComputeTopicalCoverageScore(text, queryText);
        var queryCoverageOverall = Math.Round((topicalCoverage + queryCoverageBody) / 2d, 2);
        var currency = DetectCurrency(text);
        var hasPrice = Regex.IsMatch(text, @"(?:€|\$|£)\s?\d|\b\d+[.,]?\d{0,2}\s?(EUR|USD|GBP)\b", RegexOptions.IgnoreCase);
        var hasOfferCue = Regex.IsMatch(normalizedText, @"\b(offer|deal|discount|coupon|rebate|bundle|promo|promotion)\b", RegexOptions.IgnoreCase);
        var hasAvailabilityCue = Regex.IsMatch(normalizedText, @"\b(in stock|available|sold out|delivery)\b", RegexOptions.IgnoreCase);
        var hasRatingCue = Regex.IsMatch(normalizedText, @"\b(\d(\.\d)?/5|rating|rated)\b", RegexOptions.IgnoreCase);
        var hasReviewStarsCue = html.Contains("star", StringComparison.OrdinalIgnoreCase) && Regex.IsMatch(text, @"\b\d(\.\d)?\s*(out of|/)\s*5\b", RegexOptions.IgnoreCase);
        var hasComparisonCue = Regex.IsMatch(normalizedText, @"\b(compare|comparison|versus|vs\.?|best|top)\b", RegexOptions.IgnoreCase);
        var hasBestTopCue = Regex.IsMatch(normalizedText, @"\b(best|top)\b", RegexOptions.IgnoreCase);
        var hasVsCompareCue = Regex.IsMatch(normalizedText, @"\b(vs\.?|versus|compare)\b", RegexOptions.IgnoreCase);
        var (pageType, pageTypeConfidence, pageTypeSource) = ClassifyPageType(finalUrl, structuredTypes, title, string.Join(" ", h1Matches.Select(m => StripTags(m.Groups[1].Value))), normalizedText, hasPrice, hasComparisonCue, hasSchemaProduct, hasSchemaArticle, hasSchemaOffer);

        var signals = new List<SeoSignal>
        {
            new("Title", !string.IsNullOrWhiteSpace(title), string.IsNullOrWhiteSpace(title) ? "Missing <title>" : $"Length: {title.Length}", weights.TitleWeight),
            new("MetaDescription", !string.IsNullOrWhiteSpace(metaDescription), string.IsNullOrWhiteSpace(metaDescription) ? "Missing meta description" : $"Length: {metaDescription.Length}", weights.MetaDescriptionWeight),
            new("H1", h1Matches.Count > 0, h1Matches.Count == 0 ? "Missing <h1>" : $"Count: {h1Matches.Count}", weights.H1Weight),
            new("Canonical", !string.IsNullOrWhiteSpace(canonical), string.IsNullOrWhiteSpace(canonical) ? "Missing canonical link" : canonical, weights.CanonicalWeight),
            new("Crawlability", !hasRobotsNoIndex, hasRobotsNoIndex ? "noindex detected" : "Indexable", weights.CrawlabilityWeight),
            new("Language", !string.IsNullOrWhiteSpace(htmlLang), string.IsNullOrWhiteSpace(htmlLang) ? "Missing html lang" : htmlLang, weights.LanguageWeight)
        };

        var totalWeight = signals.Sum(s => s.Weight);
        var earned = signals.Where(s => s.Passed).Sum(s => s.Weight);
        var score = totalWeight <= 0 ? 0 : Math.Round((earned / totalWeight) * 100, 2);

        return new UrlFeatureExtraction(
            normalized?.CanonicalUrl ?? finalUrl,
            normalized?.Domain ?? TryGetDomain(finalUrl),
            finalUrl,
            null,
            finalUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase),
            !string.IsNullOrWhiteSpace(title),
            title.Length,
            !string.IsNullOrWhiteSpace(metaDescription),
            metaDescription.Length,
            h1Matches.Count > 0,
            h1Matches.Count,
            h2Matches.Count,
            !string.IsNullOrWhiteSpace(canonical),
            hasRobotsNoIndex,
            !string.IsNullOrWhiteSpace(htmlLang),
            string.IsNullOrWhiteSpace(htmlLang) ? null : htmlLang,
            structuredTypes.Count > 0,
            structuredTypes,
            authorSignal,
            authorPageSignal,
            aboutSignal,
            contactSignal,
            referenceSignal,
            freshnessSignal,
            updatedAt,
            readability,
            topicalCoverage,
            score,
            signals,
            hasSchemaProduct,
            hasSchemaArticle,
            hasSchemaReview,
            hasSchemaFaqPage,
            hasSchemaBreadcrumbList,
            hasSchemaOrganization,
            hasSchemaLocalBusiness,
            hasSchemaOffer,
            publishedAt is not null,
            publishedAt,
            updatedAt is not null,
            updatedAt,
            ageInDays,
            freshnessBucket,
            bylineSignal,
            authorNameSignal,
            editorialPolicySignal,
            reviewPolicySignal,
            h3Matches.Count,
            headingStructureScore,
            wordCount,
            internalLinks,
            outboundLinks,
            languageMatchesQuery,
            queryInTitle,
            queryInH1,
            queryCoverageBody,
            queryCoverageOverall,
            hasPrice,
            currency,
            hasOfferCue,
            hasAvailabilityCue,
            hasRatingCue,
            hasReviewStarsCue,
            hasComparisonCue,
            hasBestTopCue,
            hasVsCompareCue,
            pageType,
            pageTypeConfidence,
            pageTypeSource);
    }

    private static string MatchValue(string html, string pattern)
    {
        return Regex.Match(html, pattern, RegexOptions.IgnoreCase | RegexOptions.Singleline).Groups[1].Value.Trim();
    }

    private static IReadOnlyList<string> ExtractStructuredDataTypes(string html)
    {
        var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in Regex.Matches(html, "\"@type\"\\s*:\\s*\"([^\"]+)\"", RegexOptions.IgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(match.Groups[1].Value))
            {
                result.Add(match.Groups[1].Value.Trim());
            }
        }

        foreach (Match match in Regex.Matches(html, "itemtype=[\"'][^\"']*/([^/\"']+)[\"']", RegexOptions.IgnoreCase))
        {
            if (!string.IsNullOrWhiteSpace(match.Groups[1].Value))
            {
                result.Add(match.Groups[1].Value.Trim());
            }
        }

        return result.OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static DateTimeOffset? ParseUpdatedAt(string html)
    {
        var candidates = new[]
        {
            MatchValue(html, "<meta[^>]*property=[\"']article:modified_time[\"'][^>]*content=[\"'](.*?)[\"']"),
            MatchValue(html, "\"dateModified\"\\s*:\\s*\"(.*?)\""),
            MatchValue(html, "<time[^>]*datetime=[\"'](.*?)[\"']")
        };

        foreach (var value in candidates)
        {
            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                return parsed.ToUniversalTime();
            }
        }

        return null;
    }

    private static DateTimeOffset? ParsePublishedAt(string html)
    {
        var candidates = new[]
        {
            MatchValue(html, "<meta[^>]*property=[\"']article:published_time[\"'][^>]*content=[\"'](.*?)[\"']"),
            MatchValue(html, "\"datePublished\"\\s*:\\s*\"(.*?)\""),
            MatchValue(html, "<meta[^>]*name=[\"']pubdate[\"'][^>]*content=[\"'](.*?)[\"']")
        };

        foreach (var value in candidates)
        {
            if (DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var parsed))
            {
                return parsed.ToUniversalTime();
            }
        }

        return null;
    }

    private static double ComputeReadabilityScore(string html)
    {
        var text = StripTags(html);
        if (string.IsNullOrWhiteSpace(text))
        {
            return 0;
        }

        var sentences = Math.Max(1, Regex.Matches(text, @"[.!?]+").Count);
        var words = Regex.Matches(text, @"\b[\p{L}\p{N}'-]+\b").Select(m => m.Value).ToList();
        if (words.Count == 0)
        {
            return 0;
        }

        var syllables = words.Sum(EstimateSyllables);
        var flesch = 206.835 - (1.015 * words.Count / sentences) - (84.6 * syllables / words.Count);
        return Math.Round(Math.Clamp(flesch, 0, 100), 2);
    }

    private static double ComputeTopicalCoverageScore(string html, string? queryText)
    {
        if (string.IsNullOrWhiteSpace(queryText))
        {
            return 0;
        }

        var text = StripTags(html).ToLowerInvariant();
        var terms = Regex.Matches(queryText.ToLowerInvariant(), @"\b[\p{L}\p{N}]+\b")
            .Select(m => m.Value)
            .Where(term => term.Length > 2)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (terms.Count == 0)
        {
            return 0;
        }

        var hits = terms.Count(term => text.Contains(term, StringComparison.Ordinal));
        return Math.Round((double)hits / terms.Count * 100, 2);
    }

    private static string StripTags(string html)
    {
        var withoutScripts = Regex.Replace(html, "<script[\\s\\S]*?</script>|<style[\\s\\S]*?</style>", " ", RegexOptions.IgnoreCase);
        var text = Regex.Replace(withoutScripts, "<[^>]+>", " ");
        return Regex.Replace(text, @"\s+", " ").Trim();
    }

    private static int CountWords(string text)
    {
        return Regex.Matches(text, @"\b[\p{L}\p{N}'-]+\b").Count;
    }

    private static (int InternalLinks, int OutboundLinks) CountLinks(string html, string domain)
    {
        var internalLinks = 0;
        var outboundLinks = 0;
        foreach (Match match in Regex.Matches(html, "href=[\"'](.*?)[\"']", RegexOptions.IgnoreCase | RegexOptions.Singleline))
        {
            var href = match.Groups[1].Value.Trim();
            if (string.IsNullOrWhiteSpace(href) || href.StartsWith("#", StringComparison.Ordinal))
            {
                continue;
            }

            if (!Uri.TryCreate(href, UriKind.Absolute, out var uri))
            {
                internalLinks++;
                continue;
            }

            var linkDomain = uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
            if (string.Equals(linkDomain, domain, StringComparison.OrdinalIgnoreCase))
            {
                internalLinks++;
            }
            else
            {
                outboundLinks++;
            }
        }

        return (internalLinks, outboundLinks);
    }

    private static double ComputeHeadingStructureScore(int h1Count, int h2Count, int h3Count)
    {
        var score = 0d;
        if (h1Count == 1) score += 40;
        else if (h1Count > 0) score += 20;
        if (h2Count > 0) score += 35;
        if (h3Count > 0) score += 25;
        return Math.Round(score, 2);
    }

    private static bool LanguageMatchesQuery(string htmlLang, string? queryText)
    {
        if (string.IsNullOrWhiteSpace(htmlLang) || string.IsNullOrWhiteSpace(queryText))
        {
            return false;
        }

        var expected = Regex.IsMatch(queryText, @"[ãõçáéíóúâêô]", RegexOptions.IgnoreCase) ? "pt" : "en";
        return htmlLang.StartsWith(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static bool ContainsQueryTerms(string text, string? queryText)
    {
        if (string.IsNullOrWhiteSpace(text) || string.IsNullOrWhiteSpace(queryText))
        {
            return false;
        }

        var normalizedText = text.ToLowerInvariant();
        var terms = Regex.Matches(queryText.ToLowerInvariant(), @"\b[\p{L}\p{N}]+\b")
            .Select(m => m.Value)
            .Where(term => term.Length > 3)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();
        return terms.Count > 0 && terms.All(term => normalizedText.Contains(term, StringComparison.Ordinal));
    }

    private static string? DetectCurrency(string text)
    {
        if (text.Contains("€", StringComparison.Ordinal)) return "EUR";
        if (text.Contains("$", StringComparison.Ordinal)) return "USD";
        if (text.Contains("£", StringComparison.Ordinal)) return "GBP";
        return null;
    }

    private static (string PageType, double Confidence, string Source) ClassifyPageType(
        string finalUrl,
        IReadOnlyList<string> structuredTypes,
        string title,
        string h1Text,
        string bodyText,
        bool hasPrice,
        bool hasComparisonCue,
        bool hasSchemaProduct,
        bool hasSchemaArticle,
        bool hasSchemaOffer)
    {
        var uri = Uri.TryCreate(finalUrl, UriKind.Absolute, out var parsed) ? parsed : null;
        var host = uri?.Host.ToLowerInvariant() ?? string.Empty;
        var combined = $"{title} {h1Text} {bodyText}";

        if (host.Contains("amazon.") || host.Contains("ebay.") || host.Contains("aliexpress."))
        {
            return hasPrice || hasSchemaProduct ? ("marketplace_product", 0.9, "combined") : ("marketplace_category", 0.75, "heuristic");
        }

        if (hasSchemaProduct || hasSchemaOffer || hasPrice)
        {
            return host.Contains("shop", StringComparison.OrdinalIgnoreCase) || host.Contains("store", StringComparison.OrdinalIgnoreCase)
                ? ("retailer_product", 0.85, "combined")
                : ("brand_product", 0.75, "combined");
        }

        if (hasSchemaArticle || hasComparisonCue || Regex.IsMatch(combined, @"\b(best|top|review|reviews|compare|comparison|vs)\b", RegexOptions.IgnoreCase))
        {
            return ("editorial_review_listicle", 0.8, "combined");
        }

        if (Regex.IsMatch(combined, @"\bforum|discussion|reddit\b", RegexOptions.IgnoreCase))
        {
            return ("forum_ugc", 0.8, "heuristic");
        }

        if (Regex.IsMatch(combined, @"\bnews\b", RegexOptions.IgnoreCase))
        {
            return ("news_article", 0.7, "heuristic");
        }

        if (Regex.IsMatch(combined, @"\bhelp|support|faq\b", RegexOptions.IgnoreCase))
        {
            return ("support_help", 0.7, "heuristic");
        }

        if (uri is not null && (uri.AbsolutePath == "/" || string.IsNullOrWhiteSpace(uri.AbsolutePath.Trim('/'))))
        {
            return ("brand_homepage", 0.6, "heuristic");
        }

        return ("generic_article", structuredTypes.Count > 0 ? 0.65 : 0.5, structuredTypes.Count > 0 ? "schema" : "heuristic");
    }

    private static int EstimateSyllables(string word)
    {
        var value = Regex.Replace(word.ToLowerInvariant(), @"[^a-z]", string.Empty);
        if (value.Length == 0)
        {
            return 1;
        }

        var matches = Regex.Matches(value, "[aeiouy]+");
        return Math.Max(1, matches.Count);
    }

    private static string TryGetDomain(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return string.Empty;
        }

        var host = uri.Host.ToLowerInvariant();
        return host.StartsWith("www.", StringComparison.Ordinal) ? host[4..] : host;
    }
}
