using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Hasana.Domain.Activity;
using Hasana.Domain.Capacity;
using Hasana.Domain.DailyChecks;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Hasana.Domain.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Organisations;

/// <summary>One entry in the organisation's change list: which setting a workspace admin changed.</summary>
[Index(nameof(ChangedAt))]
public sealed class OrganisationSettingChange : SettingChangeBase
{
    private const int MAX_SETTING_LENGTH = 50;

    /// <summary>Where the kind of measure stands in a recorded Weekly capacity.</summary>
    private const int CAPACITY_KIND_PART = 2;

    /// <summary>How a time of day is recorded, such as 09:30.</summary>
    private const string TIME_FORMAT = "HH:mm";

    [StringLength(MAX_SETTING_LENGTH)] public OrganisationSetting Setting { get; set; }

    /// <summary>The entry, without who or when, for a change to the keys of <paramref name="setting" />, which says no more of them than whether there were any; null when there were none before or after.</summary>
    public static OrganisationSettingChange? OfKeys(OrganisationSetting setting, RecordedKeysChange change)
    {
        (bool hasBefore, bool hasAfter) = change;
        if (!hasBefore && !hasAfter)
            return null;

        RecordedKeys to = hasAfter ? hasBefore ? RecordedKeys.Replaced : RecordedKeys.Set : RecordedKeys.None;
        return new OrganisationSettingChange
        {
            Setting = setting,
            From = [(hasBefore ? RecordedKeys.Set : RecordedKeys.None).ToString()],
            To = [to.ToString()],
        };
    }

    /// <summary>The entry, without who or when, for a change to the access of one person.</summary>
    public static OrganisationSettingChange OfPerson(OrganisationSetting setting, RecordedPersonChange change) => new()
    {
        Setting = setting,
        From = [change.Name, change.From.ToString()],
        To = [change.Name, change.To.ToString()],
    };

    /// <summary>The entry, without who or when, for connecting <paramref name="after" />, null for disconnecting, in place of <paramref name="before" />, null for none; it says of the client secret only that another was given, when nothing else changed. Null when nothing changed.</summary>
    public static OrganisationSettingChange? OfProvider(SignInProvider? before, SignInProvider? after)
    {
        string[] from = Describe(before);
        string[] to = Describe(after);
        if (!from.SequenceEqual(to))
            return new OrganisationSettingChange { Setting = OrganisationSetting.SignInProvider, From = from, To = to };

        return before?.EncryptedClientSecret == after?.EncryptedClientSecret
            ? null
            : new OrganisationSettingChange { Setting = OrganisationSetting.SignInProviderSecret, From = [RecordedKeys.Set.ToString()], To = [RecordedKeys.Replaced.ToString()] };
    }

    /// <summary>The entry, without who or when, for turning password sign-in on or off.</summary>
    public static OrganisationSettingChange OfPasswordSignIn(bool isOn) => OfSwitch(OrganisationSetting.PasswordSignIn, isOn);

    /// <summary>The entry, without who or when, for turning Daily checks on or off.</summary>
    public static OrganisationSettingChange OfDailyChecks(bool isOn) => OfSwitch(OrganisationSetting.DailyChecks, isOn);

    /// <summary>The entry, without who or when, for making or deleting a Daily check, or changing its time, language or reasons to mention people: the channel's name, the time, the language code and the reasons on each side it was there.</summary>
    public static OrganisationSettingChange OfDailyCheck(RecordedDailyCheckChange change) => new()
    {
        Setting = OrganisationSetting.DailyCheck,
        From = Describe(change.ChannelName, change.From),
        To = Describe(change.ChannelName, change.To),
    };

    /// <summary>The entries, without who or when, for making <paramref name="edit" /> to the Daily check of the channel with <paramref name="channelName" />: one for its time, language and reasons to mention people, and one for each list that changed, with the channel's name and then what the list holds on each side.</summary>
    public static IReadOnlyList<OrganisationSettingChange> OfDailyCheckEdit(string channelName, DailyCheckEdit edit)
    {
        (DailyCheckValues before, DailyCheckValues after) = edit;
        List<OrganisationSettingChange> entries = [];
        if ((before.Time, before.Language, before.Reasons) != (after.Time, after.Language, after.Reasons))
            entries.Add(OfDailyCheck(new RecordedDailyCheckChange(channelName, before, after)));

        AddList(OrganisationSetting.DailyCheckLeftOut, values => values.LeftOut);
        AddList(OrganisationSetting.DailyCheckLeaveEmoji, values => values.LeaveEmoji);
        AddList(OrganisationSetting.DailyCheckSkipDates, values => values.SkipDates);
        return entries;

        void AddList<T>(OrganisationSetting setting, Func<DailyCheckValues, IReadOnlyList<T>> itemsOf) where T : notnull
        {
            if (new Unordered<T>(itemsOf(before)) != new Unordered<T>(itemsOf(after)))
                entries.Add(new OrganisationSettingChange { Setting = setting, From = [channelName, .. itemsOf(before).Select(Describe)], To = [channelName, .. itemsOf(after).Select(Describe)] });
        }
    }

    /// <summary>The entry, without who or when, for making or else removing <paramref name="tie" />, read with its person: the person's name and the account's on the side it was there.</summary>
    public static OrganisationSettingChange OfSlackTie(SlackTie tie, bool isMade)
    {
        string[] names = [tie.Person.Name, tie.AccountName];
        return new OrganisationSettingChange { Setting = OrganisationSetting.SlackTie, From = isMade ? [] : names, To = isMade ? names : [] };
    }

    /// <summary>The entry, without who or when, for a change of who has the Daily routine: everyone or chosen teams, then the names of the teams in order.</summary>
    public static OrganisationSettingChange OfDailyRoutinePeople(RecordedRoutinePeopleChange change)
    {
        return new OrganisationSettingChange { Setting = OrganisationSetting.DailyRoutinePeople, From = Describe(change.From), To = Describe(change.To) };

        string[] Describe(OrganisationSettingValues values) =>
            [values.DailyRoutineAudience.ToString(), .. values.DailyRoutineTeamIds.Select(id => change.TeamNames[id]).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The entry, without who or when, for a change to the Organisation default of one Weekly capacity: the field name, empty for task count, then the number, empty for none, and for a Duration field the kind of measure, those at the end that say nothing left out.</summary>
    public static OrganisationSettingChange OfWeeklyCapacity(RecordedCapacityChange change) => new()
    {
        Setting = OrganisationSetting.WeeklyCapacity,
        From = Describe(change.Measure, change.From),
        To = Describe(change.Measure, change.To),
    };

    /// <summary>The measure of a Weekly capacity recorded as <paramref name="parts" />, one side of <see cref="OfWeeklyCapacity" />: of the kind recorded, or else task count or a Number field.</summary>
    public static WeeklyCapacityMeasure MeasureOf(IReadOnlyList<string> parts)
    {
        string fieldName = parts[0];
        if (parts.Count > CAPACITY_KIND_PART)
            return new WeeklyCapacityMeasure(Enum.Parse<WeeklyCapacityMeasureKind>(parts[CAPACITY_KIND_PART]), fieldName);

        return fieldName.Length == 0 ? WeeklyCapacityMeasure.TASK_COUNT : WeeklyCapacityMeasure.OfNumber(fieldName);
    }

    private static OrganisationSettingChange OfSwitch(OrganisationSetting setting, bool isOn) => new()
    {
        Setting = setting,
        From = [(!isOn).ToString()],
        To = [isOn.ToString()],
    };

    private static string Describe<T>(T item) where T : notnull => item switch
    {
        ChannelMember member => member.Name,
        DateOnly date => date.ToIsoDate(),
        _ => item.ToString()!,
    };

    private static string[] Describe(string channelName, DailyCheckValues? check) =>
        check is null ? [] : [channelName, check.Time.ToString(TIME_FORMAT, CultureInfo.InvariantCulture), check.Language.Code, check.Reasons.ToString()];

    private static string[] Describe(WeeklyCapacityMeasure measure, decimal? capacity) =>
        (measure.IsDuration, capacity) switch
        {
            (true, _) => [measure.FieldName, capacity?.ToInvariantString() ?? string.Empty, measure.Kind.ToString()],
            (false, { } value) => [measure.FieldName, value.ToInvariantString()],
            _ => [measure.FieldName],
        };

    private static string[] Describe(SignInProvider? provider) => provider is null ? [] : [provider.Issuer, provider.ClientId, .. provider.AllowedDomains];
}
