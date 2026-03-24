using App.Adapters.Contracts;
using App.Adapters.Services;

namespace App.Tests;

public sealed class AdapterSchemaValidatorTests
{
    [Fact]
    public void Validate_ReturnsNoErrors_ForValidAsset()
    {
        var asset = new SystemAdapterAsset(
            "google-serp-v1",
            "google",
            "1.0.0",
            "https://www.google.com",
            [new AdapterStepContract("Search", "type", "textarea[name='q']", false, false)],
            new AdapterExtractionContract("#search", "#search a[href]", "#pnnext", 20),
            new Dictionary<string, string>());

        var validator = new AdapterSchemaValidator();
        var errors = validator.Validate(asset);

        Assert.Empty(errors);
    }

    [Fact]
    public void Validate_ReturnsErrors_ForInvalidAsset()
    {
        var asset = new SystemAdapterAsset(
            "",
            "",
            "",
            "not-a-url",
            [
                new AdapterStepContract("", "unknown", "", false, false),
                new AdapterStepContract("Dup", "click", "#btn", false, false),
                new AdapterStepContract("Dup", "type", "#input", false, false)
            ],
            new AdapterExtractionContract("", "", null, 0),
            new Dictionary<string, string> { ["extractor"] = "" });

        var validator = new AdapterSchemaValidator();
        var errors = validator.Validate(asset);

        Assert.NotEmpty(errors);
        Assert.Contains(errors, e => e.Contains("adapter_id", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("start_url", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("duplicate step name", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("not supported", StringComparison.OrdinalIgnoreCase));
        Assert.Contains(errors, e => e.Contains("expected_min_links", StringComparison.OrdinalIgnoreCase));
    }
}
