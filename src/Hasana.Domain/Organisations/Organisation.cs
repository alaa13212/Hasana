using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.SignIn;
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

    public const int DEFAULT_REMINDER_HOUR = 8;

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

    /// <summary>The month goal years start, from 1.</summary>
    public int GoalYearStartMonth { get; set; } = GoalYear.DEFAULT_START_MONTH;

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; set; }

    /// <summary>Whether Hasana sends push messages to anyone.</summary>
    public bool IsPushOn { get; set; } = true;

    /// <summary>Whether Hasana sends messages in Slack to anyone, once it is connected.</summary>
    public bool IsSlackOn { get; set; } = true;

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read.</summary>
    public bool CanSlackNamePrivateWork { get; set; }

    /// <summary>The Reminder hour, from 0 to 23, in the organisation's time zone.</summary>
    public int ReminderHour { get; set; } = DEFAULT_REMINDER_HOUR;

    /// <summary>Whether a Report shows figures about named people to those above them.</summary>
    public bool HasNamedFigures { get; set; } = true;

    /// <summary>Whether a Form can be opened to anyone, with or without an account; while it cannot, one that was asks people to sign in.</summary>
    public bool CanOpenFormsToAnyone { get; set; }

    /// <summary>Where the workspace's team memberships and roles come from.</summary>
    public TeamSource TeamSource { get; set; } = TeamSource.Hasana;

    /// <summary>The issuer of the sign-in provider that was disconnected last, whose accounts people stay linked to; null while none was.</summary>
    [StringLength(SignInProvider.MAX_ISSUER_LENGTH)] public string? DisconnectedIssuer { get; set; }

    /// <summary>The brand colour of the light mode as <c>#rrggbb</c>; null for Hasana's own.</summary>
    [StringLength(BrandColour.HEX_LENGTH)] public string? Colour { get; set; }

    /// <summary>The brand colour of the dark mode as <c>#rrggbb</c>; null for Hasana's own.</summary>
    [StringLength(BrandColour.HEX_LENGTH)] public string? DarkColour { get; set; }

    /// <summary>The logo shown, in both modes unless there is a dark one; null for none.</summary>
    public long? LogoId { get; set; }

    /// <summary>The logo shown in the dark mode in place of <see cref="LogoId" />; null for none.</summary>
    public long? DarkLogoId { get; set; }

    /// <summary>The last day the Rules waiting for a day were checked for; null before the first check.</summary>
    public DateOnly? RuleDatesCheckedFor { get; set; }

    public BrandLogo? Logo { get; set; }

    public BrandLogo? DarkLogo { get; set; }

    /// <summary>The attachment size limit new work follows: the one set, kept within <paramref name="uploadCeilingMegabytes" />.</summary>
    public int AttachmentSizeLimitWithin(int uploadCeilingMegabytes) => Math.Min(AttachmentSizeLimitMegabytes, uploadCeilingMegabytes);

    /// <summary>
    ///     Sets <paramref name="branding" /> and returns a change list entry, without who or when, for each part that differs. A
    ///     colour or logo is recorded as no value while there is none.
    /// </summary>
    public IReadOnlyList<OrganisationSettingChange> ApplyBranding(BrandingValues branding)
    {
        string name = branding.Name.Trim();
        (OrganisationSetting Setting, string[] From, string[] To)[] values =
        [
            (OrganisationSetting.OrganisationName, [Name], [name]),
            (OrganisationSetting.Logo, Recorded(LogoId), Recorded(branding.LogoId)),
            (OrganisationSetting.DarkLogo, Recorded(DarkLogoId), Recorded(branding.DarkLogoId)),
            (OrganisationSetting.BrandColour, Recorded(Colour), Recorded(branding.Colour)),
            (OrganisationSetting.DarkBrandColour, Recorded(DarkColour), Recorded(branding.DarkColour)),
        ];
        Name = name;
        LogoId = branding.LogoId;
        DarkLogoId = branding.DarkLogoId;
        Colour = branding.Colour;
        DarkColour = branding.DarkColour;
        return Changes(values);
    }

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
            (OrganisationSetting.GoalYearStart, [GoalYearStartMonth.ToInvariantString()], [settings.GoalYearStartMonth.ToInvariantString()]),
            (OrganisationSetting.AuthenticatorCodeRequirement, [IsAuthenticatorCodeRequired.ToString()], [settings.IsAuthenticatorCodeRequired.ToString()]),
            (OrganisationSetting.PushMessages, [IsPushOn.ToString()], [settings.IsPushOn.ToString()]),
            (OrganisationSetting.SlackMessages, [IsSlackOn.ToString()], [settings.IsSlackOn.ToString()]),
            (OrganisationSetting.SlackPrivateNames, [CanSlackNamePrivateWork.ToString()], [settings.CanSlackNamePrivateWork.ToString()]),
            (OrganisationSetting.ReminderHour, [ReminderHour.ToInvariantString()], [settings.ReminderHour.ToInvariantString()]),
            (OrganisationSetting.NamedFigures, [HasNamedFigures.ToString()], [settings.HasNamedFigures.ToString()]),
            (OrganisationSetting.PublicForms, [CanOpenFormsToAnyone.ToString()], [settings.CanOpenFormsToAnyone.ToString()]),
        ];
        MemberCapacity = settings.MemberCapacity;
        BacklogCompletionWindowDays = settings.BacklogCompletionWindowDays;
        DueDateReasonPresets = presets;
        AttachmentSizeLimitMegabytes = settings.AttachmentSizeLimitMegabytes;
        GoalYearStartMonth = settings.GoalYearStartMonth;
        IsAuthenticatorCodeRequired = settings.IsAuthenticatorCodeRequired;
        IsPushOn = settings.IsPushOn;
        IsSlackOn = settings.IsSlackOn;
        CanSlackNamePrivateWork = settings.CanSlackNamePrivateWork;
        ReminderHour = settings.ReminderHour;
        HasNamedFigures = settings.HasNamedFigures;
        CanOpenFormsToAnyone = settings.CanOpenFormsToAnyone;
        return Changes(values);
    }

    private static List<OrganisationSettingChange> Changes((OrganisationSetting Setting, string[] From, string[] To)[] values) => values
        .Where(value => !value.From.SequenceEqual(value.To, StringComparer.Ordinal))
        .Select(value => new OrganisationSettingChange { Setting = value.Setting, From = value.From, To = value.To })
        .ToList();

    private static string[] Recorded(string? value) => value is null ? [] : [value];

    private static string[] Recorded(long? id) => id is { } value ? [value.ToInvariantString()] : [];
}
