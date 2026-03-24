using App.Core.Contracts;

namespace App.Core.Services;

public sealed class ExtractionValidationService
{
    public ExtractionValidationResult Validate(int actualCount, int adapterExpectedMinLinks, int queryTargetResults)
    {
        var required = Math.Max(adapterExpectedMinLinks, queryTargetResults);
        if (required <= 0)
        {
            return new ExtractionValidationResult(true, actualCount, required, "No extraction minimum configured.");
        }

        var passed = actualCount >= required;
        var message = passed
            ? $"Extraction validation passed: got {actualCount}, required >= {required}."
            : $"Extraction validation failed: got {actualCount}, required >= {required}.";

        return new ExtractionValidationResult(passed, actualCount, required, message);
    }
}
