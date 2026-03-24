namespace App.Core.Contracts;

public sealed record StudySystem(
    string Id,
    string DisplayName,
    SystemType Type,
    string DefaultUrl,
    string AdapterKey,
    bool Enabled = true,
    string? AdapterVersion = null,
    string? AdapterOverridePath = null,
    DateTimeOffset? LastCalibrationAtUtc = null);
