using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Organisations;

/// <summary>One entry in the change list: who changed which organisation setting, from what, to what and when.</summary>
[Index(nameof(ChangedAt))]
public sealed class OrganisationSettingChange
{
    private const int MAX_SETTING_LENGTH = 50;

    public long Id { get; set; }

    [StringLength(MAX_SETTING_LENGTH)] public OrganisationSetting Setting { get; set; }

    /// <summary>The value before, one string per part.</summary>
    public string[] From { get; set; } = [];

    /// <summary>The value after, one string per part.</summary>
    public string[] To { get; set; } = [];

    public long ChangedById { get; set; }

    /// <summary>The workspace admin's name when the change was made.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string ChangedByName { get; set; } = string.Empty;

    public DateTimeOffset ChangedAt { get; set; }

    /// <summary>The workspace admin who made the change.</summary>
    public Person ChangedBy { get; set; } = null!;
}
