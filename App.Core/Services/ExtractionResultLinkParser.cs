using System.Text.Json;
using System.Text.RegularExpressions;

namespace App.Core.Services;

public static class ExtractionResultLinkParser
{
    public sealed record NormalizedUrl(string RawUrl, string CanonicalUrl, string Domain);

    public static IReadOnlyList<string> ParseExtractedLinks(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return [];
        }

        var candidate = raw.Trim();
        if (candidate.StartsWith("(", StringComparison.Ordinal) && candidate.EndsWith(")", StringComparison.Ordinal))
        {
            candidate = candidate[1..^1].Trim();
        }

        for (var i = 0; i < 2; i++)
        {
            if (candidate.StartsWith("{", StringComparison.Ordinal))
            {
                break;
            }

            try
            {
                var unwrapped = JsonSerializer.Deserialize<string>(candidate);
                if (string.IsNullOrWhiteSpace(unwrapped))
                {
                    break;
                }

                candidate = unwrapped.Trim();
            }
            catch
            {
                break;
            }
        }

        try
        {
            using var doc = JsonDocument.Parse(candidate);
            var root = doc.RootElement;
            if (root.ValueKind == JsonValueKind.String)
            {
                var nested = root.GetString();
                if (!string.IsNullOrWhiteSpace(nested))
                {
                    return ParseExtractedLinks(nested);
                }
            }

            if (!root.TryGetProperty("links", out var linksElement) || linksElement.ValueKind != JsonValueKind.Array)
            {
                return ExtractHttpLinksByRegex(candidate);
            }

            var parsed = linksElement
                .EnumerateArray()
                .Where(e => e.ValueKind == JsonValueKind.String)
                .Select(e => e.GetString() ?? string.Empty)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
            return parsed.Count == 0 ? ExtractHttpLinksByRegex(candidate) : parsed;
        }
        catch
        {
            return ExtractHttpLinksByRegex(candidate);
        }
    }

    public static IReadOnlyList<string> FilterResultLinksForSystem(IEnumerable<string> links, string systemId)
    {
        var normalized = new List<string>();
        foreach (var link in links)
        {
            if (!TryNormalizeResultLink(link, systemId, out var result))
            {
                continue;
            }

            normalized.Add(result!);
        }

        return normalized
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static NormalizedUrl? NormalizeForStudy(string? rawUrl, string systemId)
    {
        if (!TryNormalizeResultLink(rawUrl, systemId, out var normalized) || string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        if (!Uri.TryCreate(normalized, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var builder = new UriBuilder(uri)
        {
            Fragment = string.Empty
        };

        var filteredQuery = ParseAndFilterQuery(builder.Query);
        builder.Query = filteredQuery.Count == 0
            ? string.Empty
            : string.Join("&", filteredQuery.Select(pair => $"{Uri.EscapeDataString(pair.Key)}={Uri.EscapeDataString(pair.Value)}"));

        var canonical = builder.Uri.ToString();
        if (canonical.EndsWith("/", StringComparison.Ordinal) &&
            string.IsNullOrWhiteSpace(builder.Query) &&
            builder.Path != "/")
        {
            canonical = canonical.TrimEnd('/');
        }

        var domain = uri.Host.ToLowerInvariant();
        if (domain.StartsWith("www.", StringComparison.Ordinal))
        {
            domain = domain[4..];
        }

        return new NormalizedUrl(rawUrl ?? string.Empty, canonical, domain);
    }

    public static IReadOnlyList<string> ApplySerpLinkHeuristics(IEnumerable<string> links, string systemId)
    {
        var sid = systemId.Trim().ToLowerInvariant();
        if (sid is not ("google" or "bing" or "yahoo" or "duckduckgo"))
        {
            return links.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        static string NormalizeHost(string host)
        {
            var value = host.Trim().ToLowerInvariant();
            if (value.StartsWith("www.", StringComparison.Ordinal))
            {
                value = value[4..];
            }

            return value;
        }

        var parsed = links
            .Select(l => Uri.TryCreate(l, UriKind.Absolute, out var u) ? u : null)
            .Where(u => u is not null)
            .Select(u => new { Uri = u!, Host = NormalizeHost(u!.Host) })
            .ToList();

        if (parsed.Count == 0)
        {
            return [];
        }

        var blockedHosts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "youtube.com",
            "youtu.be",
            "geni.us",
            "s.yimg.com",
            "i.insider.com"
        };

        var maxLinksPerDomain = sid switch
        {
            "yahoo" => 6,
            _ => 2
        };

        var domainCounts = parsed
            .GroupBy(p => p.Host, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);

        return parsed
            .Where(p => !blockedHosts.Contains(p.Host))
            .Where(p => domainCounts.TryGetValue(p.Host, out var count) && count <= maxLinksPerDomain)
            .Select(p => p.Uri.ToString())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static IReadOnlyList<string> ExtractHttpLinksByRegex(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return [];
        }

        var matches = Regex.Matches(text, @"https?://[^\s\""'<>()]+", RegexOptions.IgnoreCase);
        return matches
            .Select(m => m.Value.Replace("\\/", "/", StringComparison.Ordinal))
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static bool TryNormalizeResultLink(string? raw, string systemId, out string? normalized)
    {
        normalized = null;
        var cleanedInput = SanitizeUrlText(raw);
        if (string.IsNullOrWhiteSpace(cleanedInput) || !Uri.TryCreate(cleanedInput, UriKind.Absolute, out var uri))
        {
            return false;
        }

        var host = uri.Host.ToLowerInvariant();
        var sid = systemId.Trim().ToLowerInvariant();
        var cleaned = uri.ToString();

        if (host.Contains("google."))
        {
            if (uri.AbsolutePath.Equals("/s2/favicons", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            var wrapped = GetQueryParam(uri, "q")
                          ?? GetQueryParam(uri, "url")
                          ?? GetQueryParam(uri, "target");
            if (!string.IsNullOrWhiteSpace(wrapped) && Uri.TryCreate(wrapped, UriKind.Absolute, out var wrappedUri))
            {
                cleaned = wrappedUri.ToString();
            }
            else if (uri.AbsolutePath.Equals("/url", StringComparison.OrdinalIgnoreCase))
            {
                var q = GetQueryParam(uri, "q");
                if (Uri.TryCreate(q, UriKind.Absolute, out var qUri))
                {
                    cleaned = qUri.ToString();
                }
            }
        }
        else if (host.Contains("bing.com"))
        {
            var u = GetQueryParam(uri, "u");
            if (!string.IsNullOrWhiteSpace(u))
            {
                var decoded = TryDecodeBingRedirect(u);
                if (Uri.TryCreate(decoded, UriKind.Absolute, out var decodedUri))
                {
                    cleaned = decodedUri.ToString();
                }
            }
        }
        else if (host.Contains("duckduckgo.com"))
        {
            var uddg = GetQueryParam(uri, "uddg");
            if (!string.IsNullOrWhiteSpace(uddg) && Uri.TryCreate(uddg, UriKind.Absolute, out var ddgUri))
            {
                cleaned = ddgUri.ToString();
            }
        }
        else if (host.Contains("yahoo."))
        {
            var ru = GetQueryParam(uri, "RU") ?? GetQueryParam(uri, "ru");
            if (!string.IsNullOrWhiteSpace(ru) && Uri.TryCreate(ru, UriKind.Absolute, out var yahooUri))
            {
                cleaned = yahooUri.ToString();
            }
            else
            {
                var abs = uri.AbsoluteUri;
                var marker = abs.IndexOf("/RU=", StringComparison.OrdinalIgnoreCase);
                if (marker >= 0)
                {
                    var ruStart = marker + 4;
                    var rkMarker = abs.IndexOf("/RK=", ruStart, StringComparison.OrdinalIgnoreCase);
                    var ruPath = rkMarker > ruStart ? abs.Substring(ruStart, rkMarker - ruStart) : abs.Substring(ruStart);
                    var ruDecoded = Uri.UnescapeDataString(ruPath);
                    if (Uri.TryCreate(ruDecoded, UriKind.Absolute, out var yahooPathUri))
                    {
                        cleaned = yahooPathUri.ToString();
                    }
                }
            }
        }

        cleaned = SanitizeUrlText(cleaned);
        if (!Uri.TryCreate(cleaned, UriKind.Absolute, out var finalUri))
        {
            return false;
        }

        if (cleaned.Contains('\\', StringComparison.Ordinal) || Regex.IsMatch(cleaned, @"\s"))
        {
            return false;
        }

        if (finalUri.Scheme != Uri.UriSchemeHttp && finalUri.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var absolute = finalUri.AbsoluteUri;
        if (absolute.Contains("/https://", StringComparison.OrdinalIgnoreCase) ||
            absolute.Contains("/http://", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var finalHost = finalUri.Host.ToLowerInvariant();
        var finalPath = finalUri.AbsolutePath.ToLowerInvariant();

        if (IsBlockedResultHost(finalHost))
        {
            return false;
        }

        if (finalPath.EndsWith(".png", StringComparison.Ordinal) ||
            finalPath.EndsWith(".jpg", StringComparison.Ordinal) ||
            finalPath.EndsWith(".jpeg", StringComparison.Ordinal) ||
            finalPath.EndsWith(".gif", StringComparison.Ordinal) ||
            finalPath.EndsWith(".svg", StringComparison.Ordinal) ||
            finalPath.EndsWith(".webp", StringComparison.Ordinal) ||
            finalPath.EndsWith(".ico", StringComparison.Ordinal) ||
            finalPath.EndsWith(".mp4", StringComparison.Ordinal) ||
            finalPath.EndsWith(".mov", StringComparison.Ordinal) ||
            finalPath.EndsWith(".webm", StringComparison.Ordinal) ||
            finalPath.EndsWith(".css", StringComparison.Ordinal) ||
            finalPath.EndsWith(".js", StringComparison.Ordinal) ||
            finalPath.StartsWith("/gtag/js", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (sid is "google" && finalHost.Contains("google."))
        {
            return false;
        }

        if (sid is "bing" && finalHost.Contains("bing.com"))
        {
            return false;
        }

        if (sid is "yahoo" && finalHost.Contains("yahoo."))
        {
            return false;
        }

        if (sid is "duckduckgo" && finalHost.Contains("duckduckgo.com"))
        {
            return false;
        }

        if (sid is "chatgpt" && (finalHost.Contains("chatgpt.com") || finalHost.Contains("openai.com")))
        {
            return false;
        }

        if (sid is "chatgpt" && (
            finalHost.Contains("oaistatic.com") ||
            finalHost.Equals("x.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.EndsWith(".x.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("linkedin.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("github.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("youtube.com", StringComparison.OrdinalIgnoreCase) ||
            finalHost.Contains("salesforce.com", StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        if (sid is "gemini" && finalHost.Contains("google.com"))
        {
            return false;
        }

        if (sid is "claude" && finalHost.Contains("claude.ai"))
        {
            return false;
        }

        if (sid is "grok" && (finalHost.Contains("grok.com") || finalHost.Contains("x.com") || finalHost.Contains("twitter.com")))
        {
            return false;
        }

        if (sid is "meta-ai" && (finalHost.Contains("meta.ai") || finalHost.Contains("facebook.com")))
        {
            return false;
        }

        if ((sid is "google" or "bing" or "yahoo" or "duckduckgo") &&
            (finalUri.AbsolutePath == "/" || string.IsNullOrWhiteSpace(finalUri.AbsolutePath.Trim('/'))) &&
            string.IsNullOrWhiteSpace(finalUri.Query))
        {
            return false;
        }

        normalized = finalUri.ToString();
        return true;
    }

    private static string? GetQueryParam(Uri uri, string key)
    {
        if (string.IsNullOrWhiteSpace(uri.Query))
        {
            return null;
        }

        var query = uri.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var pair in query)
        {
            var split = pair.Split('=', 2);
            if (split.Length == 0)
            {
                continue;
            }

            if (!string.Equals(split[0], key, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var value = split.Length > 1 ? split[1] : string.Empty;
            return Uri.UnescapeDataString(value);
        }

        return null;
    }

    private static string? TryDecodeBingRedirect(string encoded)
    {
        if (string.IsNullOrWhiteSpace(encoded))
        {
            return null;
        }

        var value = Uri.UnescapeDataString(encoded);
        if (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
        {
            return value;
        }

        if (value.StartsWith("a1", StringComparison.OrdinalIgnoreCase))
        {
            value = value[2..];
        }

        value = value.Replace('-', '+').Replace('_', '/');
        while (value.Length % 4 != 0)
        {
            value += "=";
        }

        try
        {
            var bytes = Convert.FromBase64String(value);
            var decoded = System.Text.Encoding.UTF8.GetString(bytes);
            if (decoded.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                decoded.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return decoded;
            }
        }
        catch
        {
        }

        return null;
    }

    private static string SanitizeUrlText(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var cleaned = value.Trim();
        cleaned = cleaned.TrimEnd('\\');
        cleaned = cleaned.Replace("\\u003d", "=", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\u0026", "&", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\x3d", "=", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\x26", "&", StringComparison.OrdinalIgnoreCase)
                         .Replace("\\/", "/", StringComparison.Ordinal);
        cleaned = Regex.Replace(cleaned, @"\\x([0-9a-fA-F]{2})", m =>
        {
            try
            {
                var hex = m.Groups[1].Value;
                var b = Convert.ToByte(hex, 16);
                return ((char)b).ToString();
            }
            catch
            {
                return m.Value;
            }
        });
        cleaned = cleaned.Trim('"', '\'');
        cleaned = cleaned.TrimEnd(',', ';', '.');

        if (Regex.IsMatch(cleaned, @"\s"))
        {
            cleaned = Regex.Replace(cleaned, @"\s+", "%20");
        }

        return cleaned;
    }

    private static bool IsBlockedResultHost(string host)
    {
        if (string.IsNullOrWhiteSpace(host))
        {
            return true;
        }

        return host.Equals("schema.org", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("www.schema.org", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("w3.org", StringComparison.OrdinalIgnoreCase) ||
               host.Equals("www.w3.org", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("oaistatic.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("googletagmanager.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("googleadservices.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("gstatic.com", StringComparison.OrdinalIgnoreCase) ||
               host.Contains("ssl.gstatic.com", StringComparison.OrdinalIgnoreCase);
    }

    private static IReadOnlyList<KeyValuePair<string, string>> ParseAndFilterQuery(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        return query.TrimStart('?')
            .Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .Where(parts => parts.Length > 0 && !IsTrackingParameter(parts[0]))
            .Select(parts => new KeyValuePair<string, string>(
                Uri.UnescapeDataString(parts[0]),
                parts.Length > 1 ? Uri.UnescapeDataString(parts[1]) : string.Empty))
            .ToList();
    }

    private static bool IsTrackingParameter(string key)
    {
        if (string.IsNullOrWhiteSpace(key))
        {
            return true;
        }

        var value = key.Trim().ToLowerInvariant();
        return value.StartsWith("utm_", StringComparison.Ordinal) ||
               value is "fbclid" or "gclid" or "msclkid" or "mc_cid" or "mc_eid" or "ref" or "source";
    }
}
