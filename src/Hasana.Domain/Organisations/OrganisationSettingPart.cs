using System.Globalization;
using Hasana.Domain.Extensions;

namespace Hasana.Domain.Organisations;

/// <summary>One setting of <see cref="OrganisationSettingValues" />: how the change list records its value, and how the value goes from one set of values to another or to the organisation.</summary>
public sealed class OrganisationSettingPart
{
    private const string TIME_FORMAT = "HH:mm";

    /// <summary>Every setting of <see cref="OrganisationSettingValues" />.</summary>
    public static readonly IReadOnlyList<OrganisationSettingPart> ALL =
    [
        new(OrganisationSetting.TimeZone, values => [values.TimeZone], (from, to) => to with { TimeZone = from.TimeZone },
            (values, organisation) => organisation.TimeZone = values.TimeZone),
        new(OrganisationSetting.WorkWeek, values => values.WorkWeek.Select(day => day.ToString()).ToArray(), (from, to) => to with { WorkWeek = from.WorkWeek },
            (values, organisation) => organisation.WorkWeek = values.WorkWeek.ToArray()),
        new(OrganisationSetting.DefaultLanguage, values => [values.DefaultLanguage.Code], (from, to) => to with { DefaultLanguage = from.DefaultLanguage },
            (values, organisation) => organisation.DefaultLanguage = values.DefaultLanguage),
        new(OrganisationSetting.MemberCapacity, values => [values.MemberCapacity.ToInvariantString()], (from, to) => to with { MemberCapacity = from.MemberCapacity },
            (values, organisation) => organisation.MemberCapacity = values.MemberCapacity),
        new(OrganisationSetting.BacklogCompletionWindow, values => [values.BacklogCompletionWindowDays.ToInvariantString()], (from, to) => to with { BacklogCompletionWindowDays = from.BacklogCompletionWindowDays },
            (values, organisation) => organisation.BacklogCompletionWindowDays = values.BacklogCompletionWindowDays),
        new(OrganisationSetting.DueDateReasonPresets, values => values.DueDateReasonPresets.ToArray(), (from, to) => to with { DueDateReasonPresets = from.DueDateReasonPresets },
            (values, organisation) => organisation.DueDateReasonPresets = values.DueDateReasonPresets.ToArray()),
        new(OrganisationSetting.AttachmentSizeLimit, values => [values.AttachmentSizeLimitMegabytes.ToInvariantString()], (from, to) => to with { AttachmentSizeLimitMegabytes = from.AttachmentSizeLimitMegabytes },
            (values, organisation) => organisation.AttachmentSizeLimitMegabytes = values.AttachmentSizeLimitMegabytes),
        new(OrganisationSetting.GoalYearStart, values => [values.GoalYearStartMonth.ToInvariantString()], (from, to) => to with { GoalYearStartMonth = from.GoalYearStartMonth },
            (values, organisation) => organisation.GoalYearStartMonth = values.GoalYearStartMonth),
        new(OrganisationSetting.AuthenticatorCodeRequirement, values => [values.IsAuthenticatorCodeRequired.ToString()], (from, to) => to with { IsAuthenticatorCodeRequired = from.IsAuthenticatorCodeRequired },
            (values, organisation) => organisation.IsAuthenticatorCodeRequired = values.IsAuthenticatorCodeRequired),
        new(OrganisationSetting.PushMessages, values => [values.IsPushOn.ToString()], (from, to) => to with { IsPushOn = from.IsPushOn },
            (values, organisation) => organisation.IsPushOn = values.IsPushOn),
        new(OrganisationSetting.SlackMessages, values => [values.IsSlackOn.ToString()], (from, to) => to with { IsSlackOn = from.IsSlackOn },
            (values, organisation) => organisation.IsSlackOn = values.IsSlackOn),
        new(OrganisationSetting.SlackPrivateNames, values => [values.CanSlackNamePrivateWork.ToString()], (from, to) => to with { CanSlackNamePrivateWork = from.CanSlackNamePrivateWork },
            (values, organisation) => organisation.CanSlackNamePrivateWork = values.CanSlackNamePrivateWork),
        new(OrganisationSetting.ReminderHour, values => [values.ReminderHour.ToInvariantString()], (from, to) => to with { ReminderHour = from.ReminderHour },
            (values, organisation) => organisation.ReminderHour = values.ReminderHour),
        new(OrganisationSetting.DailyRoutine, values => [values.IsDailyRoutineOn.ToString()], (from, to) => to with { IsDailyRoutineOn = from.IsDailyRoutineOn },
            (values, organisation) => organisation.IsDailyRoutineOn = values.IsDailyRoutineOn),
        new(OrganisationSetting.DailyRoutinePeople, values => [values.DailyRoutineAudience.ToString(), .. values.DailyRoutineTeamIds.Select(id => id.ToInvariantString())],
            (from, to) => to with { DailyRoutineAudience = from.DailyRoutineAudience, DailyRoutineTeamIds = from.DailyRoutineTeamIds },
            (values, organisation) => (organisation.DailyRoutineAudience, organisation.DailyRoutineTeamIds) = (values.DailyRoutineAudience, values.DailyRoutineTeamIds.ToArray())),
        new(OrganisationSetting.DailyRoutineSteps, values => values.DailyRoutineSteps.Select(step => step.ToString()).ToArray(), (from, to) => to with { DailyRoutineSteps = from.DailyRoutineSteps },
            (values, organisation) => organisation.DailyRoutineSteps = values.DailyRoutineSteps.ToArray()),
        new(OrganisationSetting.DailyRoutineDeadline, values => [values.DailyRoutineDeadline.ToString(TIME_FORMAT, CultureInfo.InvariantCulture)], (from, to) => to with { DailyRoutineDeadline = from.DailyRoutineDeadline },
            (values, organisation) => organisation.DailyRoutineDeadline = values.DailyRoutineDeadline),
        new(OrganisationSetting.DailyRoutineReminder, values => [values.DailyRoutineReminder.ToString()], (from, to) => to with { DailyRoutineReminder = from.DailyRoutineReminder },
            (values, organisation) => organisation.DailyRoutineReminder = values.DailyRoutineReminder),
        new(OrganisationSetting.DailyRoutineSkipDates, values => values.DailyRoutineSkipDates.Select(date => date.ToIsoDate()).ToArray(), (from, to) => to with { DailyRoutineSkipDates = from.DailyRoutineSkipDates },
            (values, organisation) => organisation.DailyRoutineSkipDates = values.DailyRoutineSkipDates.ToArray()),
        new(OrganisationSetting.NamedFigures, values => [values.HasNamedFigures.ToString()], (from, to) => to with { HasNamedFigures = from.HasNamedFigures },
            (values, organisation) => organisation.HasNamedFigures = values.HasNamedFigures),
        new(OrganisationSetting.PublicForms, values => [values.CanOpenFormsToAnyone.ToString()], (from, to) => to with { CanOpenFormsToAnyone = from.CanOpenFormsToAnyone },
            (values, organisation) => organisation.CanOpenFormsToAnyone = values.CanOpenFormsToAnyone),
    ];

    private readonly Func<OrganisationSettingValues, OrganisationSettingValues, OrganisationSettingValues> _copy;
    private readonly Action<OrganisationSettingValues, Organisation> _write;

    /// <summary>The setting, as the change list names it.</summary>
    public OrganisationSetting Setting { get; }

    /// <summary>The setting's value among others, as the change list records it.</summary>
    public Func<OrganisationSettingValues, string[]> Record { get; }

    private OrganisationSettingPart(
        OrganisationSetting setting, Func<OrganisationSettingValues, string[]> record, Func<OrganisationSettingValues, OrganisationSettingValues, OrganisationSettingValues> copy,
        Action<OrganisationSettingValues, Organisation> write)
    {
        Setting = setting;
        Record = record;
        _copy = copy;
        _write = write;
    }

    /// <summary>Whether the setting has the same value in both.</summary>
    public bool IsSame(OrganisationSettingValues one, OrganisationSettingValues other) => Record(one).SequenceEqual(Record(other), StringComparer.Ordinal);

    /// <summary><paramref name="to" /> with the setting's value of <paramref name="from" />.</summary>
    public OrganisationSettingValues Copy(OrganisationSettingValues from, OrganisationSettingValues to) => _copy(from, to);

    /// <summary>Sets the setting of <paramref name="organisation" /> to its value in <paramref name="values" />.</summary>
    public void Write(OrganisationSettingValues values, Organisation organisation) => _write(values, organisation);
}
