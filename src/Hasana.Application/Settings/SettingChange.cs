using System.Linq.Expressions;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>One organisation setting change in the change list, with the values it recorded when it was made.</summary>
public sealed record SettingChange
{
    /// <summary>The change <see cref="OrganisationSettingChange" /> records, for the database to select.</summary>
    public static readonly Expression<Func<OrganisationSettingChange, SettingChange>> FROM_CHANGE = change => new SettingChange
    {
        Setting = change.Setting,
        From = change.From,
        To = change.To,
        ChangedBy = change.ChangedByName,
        ChangedAt = change.ChangedAt,
    };

    /// <summary>The setting changed.</summary>
    public OrganisationSetting Setting { get; init; }

    /// <summary>The setting's value before: one number for a number setting, each preset in order, a name, a colour, a logo's id, a person's name and how their access stood, a time zone, each work day, a language's code, a field name and its Weekly capacity, who has the Daily routine and the names of the teams chosen, each of its steps, its deadline, its reminder or each of its Skip dates, or the sign-in provider's issuer, client id and email domains; empty for no colour, logo or provider.</summary>
    public IReadOnlyList<string> From { get; init; } = [];

    /// <summary>The setting's value after, written as <see cref="From" /> is.</summary>
    public IReadOnlyList<string> To { get; init; } = [];

    /// <summary>The name of the workspace admin who made the change.</summary>
    public string ChangedBy { get; init; } = string.Empty;

    public DateTimeOffset ChangedAt { get; init; }
}
