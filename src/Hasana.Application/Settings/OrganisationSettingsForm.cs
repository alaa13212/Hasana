using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Goals;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;

namespace Hasana.Application.Settings;

/// <summary>What a workspace admin sets on the Organisation settings page.</summary>
public sealed class OrganisationSettingsForm
{
    /// <summary>The most Skip dates the Daily routine may have, as many as a year has days.</summary>
    private const int MAX_SKIP_DATES = 366;

    /// <summary>The settings as the admin read them, which tell those they changed from the others.</summary>
    [CompleteSettings]
    public OrganisationSettingValues Before { get; set; } = new();

    /// <summary>The organisation's IANA time zone, such as Asia/Riyadh.</summary>
    [IanaTimeZone]
    public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the organisation's one work week.</summary>
    [WorkWeek]
    public IReadOnlyList<DayOfWeek> WorkWeek { get; set; } = [];

    /// <summary>The workspace default language; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? DefaultLanguage { get; set; } = Language.WORKSPACE_DEFAULT;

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

    /// <summary>Whether Hasana sends messages in Slack to anyone or posts in a channel there, once it is connected; turning it off drops the messages still waiting.</summary>
    public bool IsSlackOn { get; set; } = true;

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read; while they may not, it shows as "a private task" and the like.</summary>
    public bool CanSlackNamePrivateWork { get; set; }

    /// <summary>The Reminder hour, from 0 to 23, in the organisation's time zone.</summary>
    [HourOfDay(Refusal.InvalidReminderHour)]
    public int ReminderHour { get; set; } = Organisation.DEFAULT_REMINDER_HOUR;

    /// <summary>Whether people have a Daily routine.</summary>
    public bool IsDailyRoutineOn { get; set; }

    /// <summary>Who has the Daily routine while it is on.</summary>
    [DefinedValue(Refusal.UnknownDailyRoutineAudience)]
    public DailyRoutineAudience DailyRoutineAudience { get; set; }

    /// <summary>The ids of the teams chosen for the Daily routine, which count only while it is for chosen teams.</summary>
    [NotEmpty(Refusal.DailyRoutineWithoutTeam, When = nameof(ShouldNameDailyRoutineTeam))]
    public IReadOnlyList<long> DailyRoutineTeamIds { get; set; } = [];

    /// <summary>The steps of the Daily routine.</summary>
    [NotEmpty(Refusal.DailyRoutineWithoutStep, When = nameof(IsDailyRoutineOn))]
    [DefinedValues(Refusal.UnknownDailyRoutineStep)]
    public IReadOnlyList<DailyRoutineStep> DailyRoutineSteps { get; set; } = Organisation.DEFAULT_DAILY_ROUTINE_STEPS;

    /// <summary>The time of day by which the Daily routine is to be finished, in hours and minutes, in the organisation's time zone.</summary>
    [RefusedWhile(Refusal.DailyRoutineTimesTooEarly, When = nameof(IsDailyRoutineTooEarly))]
    public TimeOnly DailyRoutineDeadline { get; set; } = Organisation.DEFAULT_DAILY_ROUTINE_DEADLINE;

    /// <summary>When the Daily routine reminds those with something left.</summary>
    [DefinedValue(Refusal.UnknownDailyRoutineReminder)]
    public DailyRoutineReminder DailyRoutineReminder { get; set; } = Organisation.DEFAULT_DAILY_ROUTINE_REMINDER;

    /// <summary>The Skip dates of the Daily routine.</summary>
    [LeftToService(Refusal.SkipDatePassed)]
    [MaxCount(Refusal.TooManySkipDates, MAX_SKIP_DATES)]
    public IReadOnlyList<DateOnly> DailyRoutineSkipDates { get; set; } = [];

    /// <summary>Whether a Report shows figures about named people to those above them; off, each person sees only their own.</summary>
    public bool HasNamedFigures { get; set; } = true;

    /// <summary>Whether a Form can be opened to anyone, with or without an account; while it cannot, one that was asks people to sign in.</summary>
    public bool CanOpenFormsToAnyone { get; set; }

    /// <summary>Whether the Daily routine is on for chosen teams.</summary>
    public bool ShouldNameDailyRoutineTeam => IsDailyRoutineOn && DailyRoutineAudience == DailyRoutineAudience.ChosenTeams;

    /// <summary>The times of a day of the Daily routine.</summary>
    public DailyRoutineTimes DailyRoutineTimes => new(ReminderHour, DailyRoutineDeadline, DailyRoutineReminder);

    /// <summary>Whether the Daily routine is on with a reminder, or a deadline without one, that does not come after the Reminder hour.</summary>
    public bool IsDailyRoutineTooEarly => IsDailyRoutineOn && !DailyRoutineTimes.IsPossible;

    /// <summary>A form holding <paramref name="settings" />, to be changed.</summary>
    public static OrganisationSettingsForm From(OrganisationSettingValues settings)
    {
        OrganisationSettingsForm form = new() { Before = settings };
        form.Fill(settings);
        return form;
    }

    /// <summary>What the admin makes of the settings they read.</summary>
    public OrganisationSettingsEdit ToEdit() => new(Before, new OrganisationSettingValues
    {
        TimeZone = TimeZone,
        WorkWeek = WorkWeek.Distinct().Order().ToArray(),
        DefaultLanguage = DefaultLanguage!,
        MemberCapacity = MemberCapacity,
        BacklogCompletionWindowDays = BacklogCompletionWindowDays,
        DueDateReasonPresets = DueDateReasonPresets.Select(preset => preset.Trim()).ToArray(),
        AttachmentSizeLimitMegabytes = AttachmentSizeLimitMegabytes,
        GoalYearStartMonth = GoalYearStartMonth,
        IsAuthenticatorCodeRequired = IsAuthenticatorCodeRequired,
        IsPushOn = IsPushOn,
        IsSlackOn = IsSlackOn,
        CanSlackNamePrivateWork = CanSlackNamePrivateWork,
        ReminderHour = ReminderHour,
        IsDailyRoutineOn = IsDailyRoutineOn,
        DailyRoutineAudience = DailyRoutineAudience,
        DailyRoutineTeamIds = DailyRoutineAudience == DailyRoutineAudience.ChosenTeams ? DailyRoutineTeamIds.Distinct().Order().ToArray() : [],
        DailyRoutineSteps = DailyRoutineSteps.Distinct().Order().ToArray(),
        DailyRoutineDeadline = new TimeOnly(DailyRoutineDeadline.Hour, DailyRoutineDeadline.Minute),
        DailyRoutineReminder = DailyRoutineReminder,
        DailyRoutineSkipDates = DailyRoutineSkipDates.Distinct().Order().ToArray(),
        HasNamedFigures = HasNamedFigures,
        CanOpenFormsToAnyone = CanOpenFormsToAnyone,
    });

    /// <summary>
    ///     Shows <paramref name="latest" /> for every setting the admin has not changed. With <paramref name="shouldDropOvertaken" />, those that
    ///     they changed and someone else changed meanwhile show it too.
    /// </summary>
    public void Take(OrganisationSettingValues latest, bool shouldDropOvertaken = false)
    {
        OrganisationSettingsEdit edit = ToEdit().On(latest, shouldDropOvertaken);
        Before = edit.Before;
        Fill(edit.After);
    }

    /// <summary>Drops the Skip dates before <paramref name="today" />, except those the admin adds.</summary>
    public void DropPassedSkipDates(DateOnly today)
    {
        OrganisationSettingsEdit edit = ToEdit().WithoutPassedSkipDates(today);
        Before = edit.Before;
        DailyRoutineSkipDates = edit.After.DailyRoutineSkipDates;
    }

    private void Fill(OrganisationSettingValues settings)
    {
        TimeZone = settings.TimeZone;
        WorkWeek = settings.WorkWeek;
        DefaultLanguage = settings.DefaultLanguage;
        MemberCapacity = settings.MemberCapacity;
        BacklogCompletionWindowDays = settings.BacklogCompletionWindowDays;
        DueDateReasonPresets = settings.DueDateReasonPresets;
        AttachmentSizeLimitMegabytes = settings.AttachmentSizeLimitMegabytes;
        GoalYearStartMonth = settings.GoalYearStartMonth;
        IsAuthenticatorCodeRequired = settings.IsAuthenticatorCodeRequired;
        IsPushOn = settings.IsPushOn;
        IsSlackOn = settings.IsSlackOn;
        CanSlackNamePrivateWork = settings.CanSlackNamePrivateWork;
        ReminderHour = settings.ReminderHour;
        IsDailyRoutineOn = settings.IsDailyRoutineOn;
        DailyRoutineAudience = settings.DailyRoutineAudience;
        DailyRoutineTeamIds = settings.DailyRoutineTeamIds;
        DailyRoutineSteps = settings.DailyRoutineSteps;
        DailyRoutineDeadline = settings.DailyRoutineDeadline;
        DailyRoutineReminder = settings.DailyRoutineReminder;
        DailyRoutineSkipDates = settings.DailyRoutineSkipDates;
        HasNamedFigures = settings.HasNamedFigures;
        CanOpenFormsToAnyone = settings.CanOpenFormsToAnyone;
    }
}
