using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>One organisation setting change in the change list, with the values it recorded when it was made.</summary>
public sealed record SettingChange
{
    /// <summary>The setting changed.</summary>
    public OrganisationSetting Setting { get; init; }

    /// <summary>The setting's value before: one number for a number setting, each preset in order, a name, a colour or a logo's id; empty for no colour or logo.</summary>
    public IReadOnlyList<string> From { get; init; } = [];

    /// <summary>The setting's value after, written as <see cref="From" /> is.</summary>
    public IReadOnlyList<string> To { get; init; } = [];

    /// <summary>The name of the workspace admin who made the change.</summary>
    public string ChangedBy { get; init; } = string.Empty;

    public DateTimeOffset ChangedAt { get; init; }
}
