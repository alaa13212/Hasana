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

    /// <summary>The entry, without who or when, for a change to the keys to Cloudflare Turnstile, which says no more of them than whether there were any; null when there were none before or after.</summary>
    public static OrganisationSettingChange? OfTurnstileKeys(bool hasBefore, bool hasAfter)
    {
        if (!hasBefore && !hasAfter)
            return null;

        RecordedKeys to = hasAfter ? hasBefore ? RecordedKeys.Replaced : RecordedKeys.Set : RecordedKeys.None;
        return new OrganisationSettingChange
        {
            Setting = OrganisationSetting.TurnstileKeys,
            From = [(hasBefore ? RecordedKeys.Set : RecordedKeys.None).ToString()],
            To = [to.ToString()],
        };
    }
}
