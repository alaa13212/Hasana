using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Extensions;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.Teams;

namespace Hasana.Domain.Organisations;

/// <summary>The organisation that runs this install and its organisation settings; its one row exists once setup has run.</summary>
public sealed class Organisation
{
    /// <summary>The id of the one row.</summary>
    public const int ID = 1;

    public const int DEFAULT_MEMBER_CAPACITY = 6;

    public const int DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS = 14;

    public const int DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES = 25;

    private const int MAX_TIME_ZONE_LENGTH = 100;

    [DatabaseGenerated(DatabaseGeneratedOption.None)]
    public int Id { get; set; } = ID;

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>The IANA time zone, such as Asia/Riyadh.</summary>
    [StringLength(MAX_TIME_ZONE_LENGTH)] public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the one work week.</summary>
    public DayOfWeek[] WorkWeek { get; set; } = [];

    /// <summary>The workspace default language.</summary>
    public Language DefaultLanguage { get; set; } = Language.WORKSPACE_DEFAULT;

    public DateTimeOffset SetUpAt { get; set; }

    /// <summary>The open tasks a member carries before triage shows them at capacity.</summary>
    public int MemberCapacity { get; set; } = DEFAULT_MEMBER_CAPACITY;

    /// <summary>The days of completed work a Backlog shows by default.</summary>
    public int BacklogCompletionWindowDays { get; set; } = DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>The Due date reason presets in the order offered, without Other.</summary>
    public string[] DueDateReasonPresets { get; set; } = [];

    /// <summary>The attachment size limit in megabytes, as a workspace admin set it.</summary>
    public int AttachmentSizeLimitMegabytes { get; set; } = DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES;

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; set; }

    /// <summary>Where the workspace's team memberships and roles come from.</summary>
    public TeamSource TeamSource { get; set; } = TeamSource.Hasana;

    /// <summary>The attachment size limit new work follows: the one set, kept within <paramref name="uploadCeilingMegabytes" />.</summary>
    public int AttachmentSizeLimitWithin(int uploadCeilingMegabytes) => Math.Min(AttachmentSizeLimitMegabytes, uploadCeilingMegabytes);

    /// <summary>
    ///     Sets <paramref name="settings" /> and returns a change list entry, without who or when, for each setting whose
    ///     value differs from what new work follows within <paramref name="uploadCeilingMegabytes" />.
    /// </summary>
    public IReadOnlyList<OrganisationSettingChange> Apply(OrganisationSettingValues settings, int uploadCeilingMegabytes)
    {
        string[] presets = settings.DueDateReasonPresets.Select(preset => preset.Trim()).ToArray();
        (OrganisationSetting Setting, string[] From, string[] To)[] values =
        [
            (OrganisationSetting.MemberCapacity, [MemberCapacity.ToInvariantString()], [settings.MemberCapacity.ToInvariantString()]),
            (OrganisationSetting.BacklogCompletionWindow, [BacklogCompletionWindowDays.ToInvariantString()], [settings.BacklogCompletionWindowDays.ToInvariantString()]),
            (OrganisationSetting.DueDateReasonPresets, DueDateReasonPresets, presets),
            (OrganisationSetting.AttachmentSizeLimit, [AttachmentSizeLimitWithin(uploadCeilingMegabytes).ToInvariantString()], [settings.AttachmentSizeLimitMegabytes.ToInvariantString()]),
            (OrganisationSetting.AuthenticatorCodeRequirement, [IsAuthenticatorCodeRequired.ToString()], [settings.IsAuthenticatorCodeRequired.ToString()]),
        ];
        MemberCapacity = settings.MemberCapacity;
        BacklogCompletionWindowDays = settings.BacklogCompletionWindowDays;
        DueDateReasonPresets = presets;
        AttachmentSizeLimitMegabytes = settings.AttachmentSizeLimitMegabytes;
        IsAuthenticatorCodeRequired = settings.IsAuthenticatorCodeRequired;
        return values
            .Where(value => !value.From.SequenceEqual(value.To, StringComparer.Ordinal))
            .Select(value => new OrganisationSettingChange { Setting = value.Setting, From = value.From, To = value.To })
            .ToList();
    }
}
