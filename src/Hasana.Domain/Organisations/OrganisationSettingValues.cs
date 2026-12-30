using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Goals;
using Hasana.Domain.Localisation;

namespace Hasana.Domain.Organisations;

/// <summary>The values of the organisation settings a workspace admin changes.</summary>
public record OrganisationSettingValues
{
    /// <summary>The IANA time zone, such as Asia/Riyadh.</summary>
    public string TimeZone { get; init; } = string.Empty;

    /// <summary>The days of the one work week, in the order of the week.</summary>
    public IReadOnlyList<DayOfWeek> WorkWeek { get; init; } = [];

    /// <summary>The workspace default language.</summary>
    public Language DefaultLanguage { get; init; } = Language.WORKSPACE_DEFAULT;

    /// <summary>The open tasks a member carries before triage shows them at capacity.</summary>
    public int MemberCapacity { get; init; } = Organisation.DEFAULT_MEMBER_CAPACITY;

    /// <summary>The days of completed work a Backlog shows by default.</summary>
    public int BacklogCompletionWindowDays { get; init; } = Organisation.DEFAULT_BACKLOG_COMPLETION_WINDOW_DAYS;

    /// <summary>The Due date reason presets in the order offered; Other always follows them and is never one of them.</summary>
    public IReadOnlyList<string> DueDateReasonPresets { get; init; } = [];

    /// <summary>The largest file a member attaches, in megabytes.</summary>
    public int AttachmentSizeLimitMegabytes { get; init; } = Organisation.DEFAULT_ATTACHMENT_SIZE_LIMIT_MEGABYTES;

    /// <summary>The month goal years start, from 1.</summary>
    public int GoalYearStartMonth { get; init; } = GoalYear.DEFAULT_START_MONTH;

    /// <summary>Whether every password account must have an authenticator code.</summary>
    public bool IsAuthenticatorCodeRequired { get; init; }

    /// <summary>Whether Hasana sends push messages to anyone.</summary>
    public bool IsPushOn { get; init; } = true;

    /// <summary>Whether Hasana sends messages in Slack to anyone, once it is connected.</summary>
    public bool IsSlackOn { get; init; } = true;

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read.</summary>
    public bool CanSlackNamePrivateWork { get; init; }

    /// <summary>The Reminder hour, from 0 to 23, in the organisation's time zone.</summary>
    public int ReminderHour { get; init; } = Organisation.DEFAULT_REMINDER_HOUR;

    /// <summary>Whether people have a Daily routine.</summary>
    public bool IsDailyRoutineOn { get; init; }

    /// <summary>Who has the Daily routine while it is on.</summary>
    public DailyRoutineAudience DailyRoutineAudience { get; init; }

    /// <summary>The ids of the teams chosen for the Daily routine, those retired or deleted since among them; none while it is for everyone.</summary>
    public IReadOnlyList<long> DailyRoutineTeamIds { get; init; } = [];

    /// <summary>The steps of the Daily routine, in order.</summary>
    public IReadOnlyList<DailyRoutineStep> DailyRoutineSteps { get; init; } = Organisation.DEFAULT_DAILY_ROUTINE_STEPS;

    /// <summary>The time of day by which the Daily routine is to be finished, in the organisation's time zone.</summary>
    public TimeOnly DailyRoutineDeadline { get; init; } = Organisation.DEFAULT_DAILY_ROUTINE_DEADLINE;

    /// <summary>When the Daily routine reminds those with something left.</summary>
    public DailyRoutineReminder DailyRoutineReminder { get; init; } = Organisation.DEFAULT_DAILY_ROUTINE_REMINDER;

    /// <summary>The Skip dates of the Daily routine, in order.</summary>
    public IReadOnlyList<DateOnly> DailyRoutineSkipDates { get; init; } = [];

    /// <summary>Whether a Report shows figures about named people to those above them; off, each person sees only their own.</summary>
    public bool HasNamedFigures { get; init; } = true;

    /// <summary>Whether a Form can be opened to anyone, with or without an account.</summary>
    public bool CanOpenFormsToAnyone { get; init; }

    /// <summary>The values <paramref name="organisation" /> holds, with its attachment size limit kept within <paramref name="uploadCeilingMegabytes" />.</summary>
    public static OrganisationSettingValues Of(Organisation organisation, int uploadCeilingMegabytes) => new()
    {
        TimeZone = organisation.TimeZone,
        WorkWeek = organisation.WorkWeek,
        DefaultLanguage = organisation.DefaultLanguage,
        MemberCapacity = organisation.MemberCapacity,
        BacklogCompletionWindowDays = organisation.BacklogCompletionWindowDays,
        DueDateReasonPresets = organisation.DueDateReasonPresets,
        AttachmentSizeLimitMegabytes = organisation.AttachmentSizeLimitWithin(uploadCeilingMegabytes),
        GoalYearStartMonth = organisation.GoalYearStartMonth,
        IsAuthenticatorCodeRequired = organisation.IsAuthenticatorCodeRequired,
        IsPushOn = organisation.IsPushOn,
        IsSlackOn = organisation.IsSlackOn,
        CanSlackNamePrivateWork = organisation.CanSlackNamePrivateWork,
        ReminderHour = organisation.ReminderHour,
        IsDailyRoutineOn = organisation.IsDailyRoutineOn,
        DailyRoutineAudience = organisation.DailyRoutineAudience,
        DailyRoutineTeamIds = organisation.DailyRoutineTeamIds,
        DailyRoutineSteps = organisation.DailyRoutineSteps,
        DailyRoutineDeadline = organisation.DailyRoutineDeadline,
        DailyRoutineReminder = organisation.DailyRoutineReminder,
        DailyRoutineSkipDates = organisation.DailyRoutineSkipDates,
        HasNamedFigures = organisation.HasNamedFigures,
        CanOpenFormsToAnyone = organisation.CanOpenFormsToAnyone,
    };
}
