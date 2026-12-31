using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Calendar;
using Hasana.Domain.DailyRoutines;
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

    public const DailyRoutineReminder DEFAULT_DAILY_ROUTINE_REMINDER = DailyRoutineReminder.HalfHour;

    private const int MAX_TIME_ZONE_LENGTH = 100;

    /// <summary>The deadline the Daily routine has at first.</summary>
    public static readonly TimeOnly DEFAULT_DAILY_ROUTINE_DEADLINE = new(13, 0);

    /// <summary>The steps the Daily routine has at first.</summary>
    public static readonly DailyRoutineStep[] DEFAULT_DAILY_ROUTINE_STEPS = [DailyRoutineStep.Inbox, DailyRoutineStep.LateTasks, DailyRoutineStep.PlannedWork, DailyRoutineStep.TodaysUpdate];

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

    /// <summary>Whether Hasana sends messages in Slack to anyone or posts in a channel there, once it is connected.</summary>
    public bool IsSlackOn { get; set; } = true;

    /// <summary>Whether messages in Slack may name work that not everyone in the workspace may read.</summary>
    public bool CanSlackNamePrivateWork { get; set; }

    /// <summary>The Reminder hour, from 0 to 23, in the organisation's time zone.</summary>
    public int ReminderHour { get; set; } = DEFAULT_REMINDER_HOUR;

    /// <summary>Whether people have a Daily routine.</summary>
    public bool IsDailyRoutineOn { get; set; }

    /// <summary>Who has the Daily routine while it is on.</summary>
    public DailyRoutineAudience DailyRoutineAudience { get; set; }

    /// <summary>The ids of the teams chosen for the Daily routine, those retired or deleted since among them; none while it is for everyone.</summary>
    public long[] DailyRoutineTeamIds { get; set; } = [];

    /// <summary>The steps of the Daily routine, in order.</summary>
    public DailyRoutineStep[] DailyRoutineSteps { get; set; } = DEFAULT_DAILY_ROUTINE_STEPS;

    /// <summary>The time of day by which the Daily routine is to be finished, in the organisation's time zone.</summary>
    public TimeOnly DailyRoutineDeadline { get; set; } = DEFAULT_DAILY_ROUTINE_DEADLINE;

    /// <summary>When the Daily routine reminds those with something left.</summary>
    public DailyRoutineReminder DailyRoutineReminder { get; set; } = DEFAULT_DAILY_ROUTINE_REMINDER;

    /// <summary>The Skip dates of the Daily routine, in order, of which those passed are dropped.</summary>
    public DateOnly[] DailyRoutineSkipDates { get; set; } = [];

    /// <summary>The last day whose reminders of the Daily routine all went out, or on which none was to go out any more; null before the first.</summary>
    public DateOnly? DailyRoutineRemindedOn { get; set; }

    /// <summary>The ids of the people for whom the reminder of <see cref="DailyRoutineRemindedOn" /> failed and is tried again until the deadline.</summary>
    public long[] DailyRoutineUnremindedIds { get; set; } = [];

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

    /// <summary>The times of a day of the Daily routine.</summary>
    public DailyRoutineTimes DailyRoutineTimes => new(ReminderHour, DailyRoutineDeadline, DailyRoutineReminder);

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
    ///     Sets what <paramref name="edit" /> changed and returns a change list entry, without who or when, for each setting whose
    ///     value differs from what new work follows, told with what <paramref name="readout" /> gives.
    /// </summary>
    public IReadOnlyList<OrganisationSettingChange> Apply(OrganisationSettingsEdit edit, OrganisationSettingsReadout readout)
    {
        IReadOnlyList<OrganisationSettingPart> changed = edit.Changed;
        OrganisationSettingValues followed = OrganisationSettingValues.Of(this, readout.UploadCeilingMegabytes);
        List<OrganisationSettingChange> changes = changed.Where(part => !part.IsSame(followed, edit.After)).Select(part => part.Setting == OrganisationSetting.DailyRoutinePeople
            ? OrganisationSettingChange.OfDailyRoutinePeople(new RecordedRoutinePeopleChange(followed, edit.After, readout.TeamNames))
            : new OrganisationSettingChange { Setting = part.Setting, From = part.Record(followed), To = part.Record(edit.After) }).ToList();
        foreach (OrganisationSettingPart part in changed)
            part.Write(edit.After, this);

        return changes;
    }

    /// <summary>The organisation's working calendar, whose now is that of <paramref name="clock" />.</summary>
    public WorkingCalendar CalendarBy(TimeProvider clock) => new(new CalendarSettings(WorkWeek, TimeZone), clock);

    /// <summary>Whether there is a Daily routine on <paramref name="day" />, a day of <paramref name="calendar" />.</summary>
    public bool HasDailyRoutineOn(DateOnly day, WorkingCalendar calendar) => IsDailyRoutineOn && calendar.IsWorkingDay(day) && !DailyRoutineSkipDates.Contains(day);

    /// <summary>When the Daily routine reminds on the day it is in <paramref name="calendar" />; null when it does not.</summary>
    public DailyRoutineReminderTime? FindReminderToday(WorkingCalendar calendar) =>
        DailyRoutineTimes.RemindsAt is { } time && HasDailyRoutineOn(calendar.Today, calendar) ? new DailyRoutineReminderTime(calendar.TimeZoneId, calendar.Today, time) : null;

    /// <summary>Whether it is between the reminder of the Daily routine and its deadline in <paramref name="calendar" />.</summary>
    public bool IsDailyRoutineReminderTime(WorkingCalendar calendar) =>
        FindReminderToday(calendar) is { } reminder && calendar.TimeOfDay >= reminder.Time && calendar.TimeOfDay < DailyRoutineDeadline;

    /// <summary>Whether today's reminder of the Daily routine may still go out now in <paramref name="calendar" /> to the person with <paramref name="personId" />.</summary>
    public bool CanRemindOfDailyRoutine(long personId, WorkingCalendar calendar) =>
        IsDailyRoutineReminderTime(calendar) && (DailyRoutineRemindedOn != calendar.Today || DailyRoutineUnremindedIds.Contains(personId));

    /// <summary>Settles today's reminders of the Daily routine in <paramref name="calendar" /> for everyone but those with <paramref name="failedIds" />; those settled before stay so.</summary>
    public void SettleDailyRoutineReminders(IReadOnlyCollection<long> failedIds, WorkingCalendar calendar)
    {
        DailyRoutineUnremindedIds = DailyRoutineRemindedOn == calendar.Today ? DailyRoutineUnremindedIds.Intersect(failedIds).ToArray() : failedIds.ToArray();
        DailyRoutineRemindedOn = calendar.Today;
    }

    /// <summary>Leaves today without a reminder of the Daily routine when it now is at another time in <paramref name="calendar" /> than <paramref name="before" />, null for none, and that has passed.</summary>
    public void PassOverDailyRoutineReminder(DailyRoutineReminderTime? before, WorkingCalendar calendar)
    {
        if (FindReminderToday(calendar) is not { } reminder || reminder == before || reminder.Time > calendar.TimeOfDay)
            return;

        DailyRoutineRemindedOn = reminder.Day;
        DailyRoutineUnremindedIds = [];
    }

    /// <summary>Forgets the Skip dates of the Daily routine before <paramref name="today" />.</summary>
    public void DropPassedSkipDates(DateOnly today) => DailyRoutineSkipDates = DailyRoutineSkipDates.Where(date => date >= today).ToArray();

    private static List<OrganisationSettingChange> Changes((OrganisationSetting Setting, string[] From, string[] To)[] values) => values
        .Where(value => !value.From.SequenceEqual(value.To, StringComparer.Ordinal))
        .Select(value => new OrganisationSettingChange { Setting = value.Setting, From = value.From, To = value.To })
        .ToList();

    private static string[] Recorded(string? value) => value is null ? [] : [value];

    private static string[] Recorded(long? id) => id is { } value ? [value.ToInvariantString()] : [];
}
