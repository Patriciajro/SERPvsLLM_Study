namespace App.Core.Contracts;

public sealed record QuerySpec(
    string Id,
    string BaseQuery,
    string Lang,
    string? Rationale,
    IReadOnlyList<string> Citations,
    int SerpPages,
    int TargetResults,
    string LlmSuffix,
    string IntentClass = "commercial-consideration",
    string AdUseCase = "product-service",
    string Vertical = "unspecified",
    bool LocalityFlag = false,
    bool SeasonalFlag = false,
    bool BrandFlag = false,
    string? Notes = null)
{
    public string BuildPrompt() => $"{BaseQuery}{LlmSuffix}";
}
