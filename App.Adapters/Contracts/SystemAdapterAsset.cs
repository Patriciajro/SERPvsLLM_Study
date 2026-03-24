namespace App.Adapters.Contracts;

public sealed record AdapterStepContract(
    string Name,
    string Action,
    string Selector,
    bool RequiresLogin,
    bool IsExtractionStep);

public sealed record AdapterExtractionContract(
    string ResultContainerSelector,
    string LinkSelector,
    string? NextPageSelector,
    int ExpectedMinLinks);

public sealed record SystemAdapterAsset(
    string AdapterId,
    string SystemId,
    string Version,
    string StartUrl,
    IReadOnlyList<AdapterStepContract> Steps,
    AdapterExtractionContract Extraction,
    IReadOnlyDictionary<string, string> Scripts);
