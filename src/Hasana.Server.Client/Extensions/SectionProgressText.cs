using Hasana.Application.Sections;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>How far a section of a project is, in words.</summary>
public static class SectionProgressText
{
    /// <summary>What stands on the section's heading, such as "6 of 9", "All 5 done" or, for a Backlog's, "2 open, 3 done in 14 days".</summary>
    public static LocalizedString SectionFigure(this IStringLocalizer<Strings> localizer, SectionProgress section)
    {
        if (section.WindowDays is { } days)
            return localizer["SectionInWindow".PluralKey(days), section.Open, section.Completed, days];

        if (section.IsFinished)
            return section.TaskCount == 1 ? localizer["SectionOneDone"] : localizer["SectionAllDone", section.TaskCount];

        return localizer["SectionDoneOf", section.Completed, section.TaskCount];
    }

    /// <summary>What ends the section's line on the Overview: its <see cref="SectionFigure" />, only the open tasks for a Backlog's, or that it has none.</summary>
    public static LocalizedString SectionTotal(this IStringLocalizer<Strings> localizer, SectionProgress section)
    {
        if (section.TaskCount == 0)
            return localizer["SectionNoTasks"];

        return section.WindowDays is null ? localizer["SectionDoneOf", section.Completed, section.TaskCount] : localizer["SectionOpen", section.Open];
    }

    /// <summary>The figures of the section in words: how many tasks are completed, and of the open ones how many are late, in review and awaiting a decision.</summary>
    public static LocalizedString SectionSplit(this IStringLocalizer<Strings> localizer, SectionProgress section)
    {
        LocalizedString done = section.WindowDays is null ? localizer["ProgressTasks", section.Completed, section.TaskCount] : localizer.SectionFigure(section);
        return localizer["SectionSplit", done, section.Open, section.Late, section.InReview, section.AwaitingDecision];
    }

    /// <summary>What <paramref name="part" /> holds, the completed one within the <paramref name="windowDays" /> of a Backlog's completion window.</summary>
    public static LocalizedString SectionPartName(this IStringLocalizer<Strings> localizer, SectionPart part, int? windowDays) =>
        part == SectionPart.Completed && windowDays is { } days ? localizer["SectionCompletedInWindow".PluralKey(days), days] : new LocalizedString(nameof(SectionPart), localizer.Name(part));
}
