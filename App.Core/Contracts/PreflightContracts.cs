namespace App.Core.Contracts;

public enum PreflightSeverity
{
    Info,
    Warning,
    Error
}

public sealed record PreflightCheckResult(
    string CheckId,
    bool Passed,
    PreflightSeverity Severity,
    string Message);
