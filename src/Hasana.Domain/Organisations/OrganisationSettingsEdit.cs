namespace Hasana.Domain.Organisations;

/// <summary>What a workspace admin makes of the organisation settings they read.</summary>
/// <param name="Before">The settings as the admin read them.</param>
/// <param name="After">The settings as the admin wants them.</param>
public sealed record OrganisationSettingsEdit(OrganisationSettingValues Before, OrganisationSettingValues After)
{
    /// <summary>The settings the admin changed.</summary>
    public IReadOnlyList<OrganisationSettingPart> Changed => OrganisationSettingPart.ALL.Where(part => !part.IsSame(Before, After)).ToList();

    /// <summary>This edit without the Skip dates before <paramref name="today" />, except those the admin adds.</summary>
    public OrganisationSettingsEdit WithoutPassedSkipDates(DateOnly today) => new(
        Before with { DailyRoutineSkipDates = Before.DailyRoutineSkipDates.Where(date => date >= today).ToArray() },
        After with { DailyRoutineSkipDates = After.DailyRoutineSkipDates.Where(date => date >= today || !Before.DailyRoutineSkipDates.Contains(date)).ToArray() });

    /// <summary>Whether <paramref name="now" /> has another value than the admin read, and than they want, for a setting they changed.</summary>
    public bool IsOvertakenBy(OrganisationSettingValues now) => Changed.Any(part => !part.IsSame(now, Before) && !part.IsSame(now, After));

    /// <summary>
    ///     The edit with every setting the admin did not change as <paramref name="latest" /> has it. With <paramref name="shouldDropOvertaken" />,
    ///     those that they changed and someone else changed meanwhile too.
    /// </summary>
    public OrganisationSettingsEdit On(OrganisationSettingValues latest, bool shouldDropOvertaken)
    {
        OrganisationSettingsEdit edit = this;
        foreach (OrganisationSettingPart part in OrganisationSettingPart.ALL)
        {
            if (part.IsSame(Before, After) || (shouldDropOvertaken && !part.IsSame(latest, Before)))
                edit = new OrganisationSettingsEdit(part.Copy(latest, edit.Before), part.Copy(latest, edit.After));
        }

        return edit;
    }
}
