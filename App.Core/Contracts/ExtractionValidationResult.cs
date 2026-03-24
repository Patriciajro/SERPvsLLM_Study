namespace App.Core.Contracts;

public sealed record ExtractionValidationResult(
    bool Passed,
    int ActualCount,
    int RequiredMinimum,
    string Message);
