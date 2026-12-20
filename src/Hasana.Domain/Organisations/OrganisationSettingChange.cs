using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Organisations;

/// <summary>One entry in the organisation's change list: which setting a workspace admin changed.</summary>
[Index(nameof(ChangedAt))]
public sealed class OrganisationSettingChange : SettingChangeBase
{
    private const int MAX_SETTING_LENGTH = 50;

    [StringLength(MAX_SETTING_LENGTH)] public OrganisationSetting Setting { get; set; }
}
