using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>What a workspace admin sets on the Organisation settings page.</summary>
public sealed class OrganisationSettingsForm
{
    [PositiveNumber(Refusal.InvalidMemberCapacity)]
    public int MemberCapacity { get; set; } = Organisation.DEFAULT_MEMBER_CAPACITY;

    [PositiveNumber(Refusal.InvalidBacklogCompletionWindow)]
    public int BacklogCompletionWindowDays { get; set; } = Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>The Due date reason presets in the order offered, without Other, which always follows them.</summary>
    [ValidReasonPresets]
    [DistinctNames(Refusal.DuplicateDueDateReasonPreset)]
    [NotOtherReason]
    public IReadOnlyList<string> DueDateReasonPresets { get; set; } = [];

    /// <summary>The largest file a member attaches, in megabytes.</summary>
    [PositiveNumber(Refusal.InvalidAttachmentSizeLimit)]
    public int AttachmentSizeLimitMegabytes { get; set; } = Organisation.DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES;

    /// <summary>The month goal years start, from 1.</summary>
    [PositiveNumber(Refusal.InvalidGoalYearStartMonth, Max = GoalYear.MONTHS)]
    public int GoalYearStartMonth { get; set; } = GoalYear.DEFAULT_START_MONTH;

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; set; }

    /// <summary>Whether Hasana sends push messages to anyone; turning it off drops the messages still waiting.</summary>
    public bool IsPushOn { get; set; } = true;

    /// <summary>Whether Hasana sends messages in Slack to anyone, once it is connected; turning it off drops the messages still waiting.</summary>
    public bool IsSlackOn { get; set; } = true;

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read; while they may not, it shows as "a private task" and the like.</summary>
    public bool CanSlackNamePrivateWork { get; set; }

    /// <summary>The Reminder hour, from 0 to 23, in the organisation's time zone.</summary>
    [HourOfDay(Refusal.InvalidReminderHour)]
    public int ReminderHour { get; set; } = Organisation.DEFAULT_REMINDER_HOUR;

    /// <summary>Whether a Report shows figures about named people to those above them; off, each person sees only their own.</summary>
    public bool HasNamedFigures { get; set; } = true;

    /// <summary>Whether a Form can be opened to anyone, with or without an account; while it cannot, one that was asks people to sign in.</summary>
    public bool CanOpenFormsToAnyone { get; set; }

    /// <summary>A form holding <paramref name="settings" />, to be changed.</summary>
    public static OrganisationSettingsForm From(OrganisationSettings settings) => new()
    {
        MemberCapacity = settings.MemberCapacity,
        BacklogCompletionWindowDays = settings.BacklogCompletionWindowDays,
        DueDateReasonPresets = settings.DueDateReasonPresets,
        AttachmentSizeLimitMegabytes = settings.AttachmentSizeLimitMegabytes,
        GoalYearStartMonth = settings.GoalYearStartMonth,
        IsAuthenticatorCodeRequired = settings.IsAuthenticatorCodeRequired,
        IsPushOn = settings.IsPushOn,
        IsSlackOn = settings.IsSlackOn,
        CanSlackNamePrivateWork = settings.CanSlackNamePrivateWork,
        ReminderHour = settings.ReminderHour,
        HasNamedFigures = settings.HasNamedFigures,
        CanOpenFormsToAnyone = settings.CanOpenFormsToAnyone,
    };

    /// <summary>The values the form holds.</summary>
    public OrganisationSettingValues ToValues() => new()
    {
        MemberCapacity = MemberCapacity,
        BacklogCompletionWindowDays = BacklogCompletionWindowDays,
        DueDateReasonPresets = DueDateReasonPresets,
        AttachmentSizeLimitMegabytes = AttachmentSizeLimitMegabytes,
        GoalYearStartMonth = GoalYearStartMonth,
        IsAuthenticatorCodeRequired = IsAuthenticatorCodeRequired,
        IsPushOn = IsPushOn,
        IsSlackOn = IsSlackOn,
        CanSlackNamePrivateWork = CanSlackNamePrivateWork,
        ReminderHour = ReminderHour,
        HasNamedFigures = HasNamedFigures,
        CanOpenFormsToAnyone = CanOpenFormsToAnyone,
    };
}
