using Hasana.Application.Projects;
using Hasana.Application.Sections;

namespace Hasana.Infrastructure.Projects;

/// <summary>The Section progress of a project's sections, and how many tasks it lists in them and outside any; null where neither was counted.</summary>
internal sealed record ProjectProgress(IReadOnlyList<SectionProgress> Sections, TaskTotals? Totals)
{
    /// <summary>What is known of a project nothing was counted in.</summary>
    public static readonly ProjectProgress NONE = new([], null);

    /// <summary>What <paramref name="counted" /> tells of a project with <paramref name="sections" />.</summary>
    public static ProjectProgress From(IReadOnlyList<SectionHeading> sections, SectionTallies counted)
    {
        TaskTotals totals = new(CountOf(_ => true), CountOf(part => part is not (null or SectionPart.Completed)), CountOf(part => part == SectionPart.Completed), counted.WindowDays);
        return new ProjectProgress(SectionProgress.ListOf(sections, counted), totals);

        int CountOf(Func<SectionPart?, bool> isCounted) => counted.Tallies.Where(tally => isCounted(tally.Part)).Sum(tally => tally.Count);
    }
}
