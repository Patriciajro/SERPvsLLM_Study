using App.Core.Contracts;

namespace App.Core.Services;

public sealed class LinkExtractionService
{
    public IReadOnlyList<string> DistinctHttpLinks(IEnumerable<ExtractionLink> links)
    {
        return links
            .Select(x => x.Url.Trim())
            .Where(x => Uri.TryCreate(x, UriKind.Absolute, out var uri) &&
                        (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
