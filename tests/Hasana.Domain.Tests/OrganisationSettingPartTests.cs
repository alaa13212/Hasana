using System.Reflection;
using Hasana.Domain.DailyRoutines;
using Hasana.Domain.Localisation;
using Hasana.Domain.Organisations;

namespace Hasana.Domain.Tests;

public sealed class OrganisationSettingPartTests
{
    private static readonly OrganisationSettingValues DEFAULTS = new();

    public static TheoryData<string> Settings => new(typeof(OrganisationSettingValues).GetProperties().Select(property => property.Name));

    [Theory]
    [MemberData(nameof(Settings))]
    public void Every_setting_has_one_part_which_notices_and_copies_its_change(string setting)
    {
        PropertyInfo property = typeof(OrganisationSettingValues).GetProperty(setting)!;
        OrganisationSettingValues changed = new();
        property.SetValue(changed, AnotherThan(property.GetValue(changed)));

        OrganisationSettingPart part = Assert.Single(OrganisationSettingPart.ALL, part => !part.IsSame(DEFAULTS, changed));

        Assert.Equal(property.GetValue(changed), property.GetValue(part.Copy(changed, DEFAULTS)));
    }

    private static object AnotherThan(object? value) => value switch
    {
        bool isOn => !isOn,
        int number => number + 1,
        string text => $"{text}x",
        Language => Language.ARABIC,
        IReadOnlyList<DayOfWeek> => new[] { DayOfWeek.Friday },
        IReadOnlyList<string> => new[] { "Scope changed" },
        IReadOnlyList<long> => new[] { 1L },
        DailyRoutineAudience => DailyRoutineAudience.ChosenTeams,
        TimeOnly time => time.AddMinutes(45),
        DailyRoutineReminder => DailyRoutineReminder.Hour,
        IReadOnlyList<DateOnly> => new[] { new DateOnly(2026, 12, 25) },
        _ => throw new NotSupportedException($"Say what another {value?.GetType().Name} is."),
    };
}
