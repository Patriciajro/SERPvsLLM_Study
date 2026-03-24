using App.Adapters.Contracts;

namespace App.Adapters.Services;

public sealed class AdapterSchemaValidator
{
    private static readonly HashSet<string> AllowedActions = new(StringComparer.OrdinalIgnoreCase)
    {
        "type",
        "click",
        "submit",
        "extract",
        "wait"
    };

    public IReadOnlyList<string> Validate(SystemAdapterAsset asset)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(asset.AdapterId)) errors.Add("adapter_id is required");
        if (string.IsNullOrWhiteSpace(asset.SystemId)) errors.Add("system_id is required");
        if (string.IsNullOrWhiteSpace(asset.Version)) errors.Add("version is required");
        if (!Uri.TryCreate(asset.StartUrl, UriKind.Absolute, out _)) errors.Add("start_url must be absolute");
        if (asset.Steps.Count == 0) errors.Add("at least one step is required");
        if (string.IsNullOrWhiteSpace(asset.Extraction.ResultContainerSelector)) errors.Add("extraction.result_container_selector is required");
        if (string.IsNullOrWhiteSpace(asset.Extraction.LinkSelector)) errors.Add("extraction.link_selector is required");
        if (asset.Extraction.ExpectedMinLinks <= 0) errors.Add("extraction.expected_min_links must be > 0");

        var duplicateNames = asset.Steps
            .Where(s => !string.IsNullOrWhiteSpace(s.Name))
            .GroupBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1)
            .Select(g => g.Key)
            .ToList();

        foreach (var duplicateName in duplicateNames)
        {
            errors.Add($"duplicate step name: {duplicateName}");
        }

        for (var index = 0; index < asset.Steps.Count; index++)
        {
            var step = asset.Steps[index];
            if (string.IsNullOrWhiteSpace(step.Name))
            {
                errors.Add($"steps[{index}].name is required");
            }

            if (string.IsNullOrWhiteSpace(step.Action))
            {
                errors.Add($"steps[{index}].action is required");
            }
            else if (!AllowedActions.Contains(step.Action))
            {
                errors.Add($"steps[{index}].action '{step.Action}' is not supported");
            }

            if (string.IsNullOrWhiteSpace(step.Selector) && !string.Equals(step.Action, "wait", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add($"steps[{index}].selector is required for action '{step.Action}'");
            }
        }

        foreach (var script in asset.Scripts)
        {
            if (string.IsNullOrWhiteSpace(script.Key))
            {
                errors.Add("scripts key cannot be empty");
            }
            else if (string.IsNullOrWhiteSpace(script.Value))
            {
                errors.Add($"scripts['{script.Key}'] cannot be empty");
            }
        }

        return errors;
    }
}
