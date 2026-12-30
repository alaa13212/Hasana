using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Activity;
using Hasana.Domain.Capacity;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Organisations;

/// <summary>One entry in the organisation's change list: which setting a workspace admin changed.</summary>
[Index(nameof(ChangedAt))]
public sealed class OrganisationSettingChange : SettingChangeBase
{
    private const int MAX_SETTING_LENGTH = 50;

    /// <summary>Where the kind of measure stands in a recorded Weekly capacity.</summary>
    private const int CAPACITY_KIND_PART = 2;

    [StringLength(MAX_SETTING_LENGTH)] public OrganisationSetting Setting { get; set; }

    /// <summary>The ids of the teams chosen for the Daily routine before and after, until <see cref="NameTeams" /> has them named; none for another setting.</summary>
    public IReadOnlyList<long> ReadRoutineTeamIds() => Setting == OrganisationSetting.DailyRoutinePeople ? From.Skip(1).Concat(To.Skip(1)).Select(id => id.ParseInvariant<long>()).Distinct().ToList() : [];

    /// <summary>Has a change of who has the Daily routine tell each chosen team by its name in <paramref name="names" /> instead of its id.</summary>
    public void NameTeams(IReadOnlyDictionary<long, string> names)
    {
        From = Named(From);
        To = Named(To);

        string[] Named(string[] people) => [people[0], .. people.Skip(1).Select(id => names[id.ParseInvariant<long>()]).Order(StringComparer.CurrentCultureIgnoreCase)];
    }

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
    public static OrganisationSettingChange OfPasswordSignIn(bool isOn) => new()
    {
        Setting = OrganisationSetting.PasswordSignIn,
        From = [(!isOn).ToString()],
        To = [isOn.ToString()],
    };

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

    private static string[] Describe(WeeklyCapacityMeasure measure, decimal? capacity) =>
        (measure.IsDuration, capacity) switch
        {
            (true, _) => [measure.FieldName, capacity?.ToInvariantString() ?? string.Empty, measure.Kind.ToString()],
            (false, { } value) => [measure.FieldName, value.ToInvariantString()],
            _ => [measure.FieldName],
        };

    private static string[] Describe(SignInProvider? provider) => provider is null ? [] : [provider.Issuer, provider.ClientId, .. provider.AllowedDomains];
}
