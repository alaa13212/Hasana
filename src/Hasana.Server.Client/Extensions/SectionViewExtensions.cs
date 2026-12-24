using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Extensions;

/// <summary>Where drops, arrow keys and new tasks go, among sections as they show.</summary>
internal static class SectionViewExtensions
{
    /// <summary>The task shown that a drop lands before, or else the one it lands after.</summary>
    public static Neighbour NeighbourOf(this IEnumerable<SectionView> sections, ItemDrop drop)
    {
        List<TaskRow> others = sections.Single(section => section.Id == drop.SectionId).Tasks.Where(task => task.Id != drop.ItemId).ToList();
        bool isPastLast = drop.Position > others.Count;
        TaskRow? neighbour = isPastLast ? others.LastOrDefault() : others[drop.Position - 1];
        return new Neighbour(neighbour?.Id, isPastLast && neighbour is not null);
    }

    /// <summary>The place one up or down from a task's own, into the next section at the end of its own; null at either end of the list.</summary>
    public static ItemDrop? PlaceBeside(this IReadOnlyList<SectionView> sections, long taskId, bool isUp)
    {
        int section = sections.ToList().FindIndex(view => view.Tasks.Any(task => task.Id == taskId));
        int position = sections[section].Tasks.ToList().FindIndex(task => task.Id == taskId) + (isUp ? 0 : 2);
        if (position >= 1 && position <= sections[section].Tasks.Count)
            return new ItemDrop(taskId, sections[section].Id, position);

        int next = isUp ? section - 1 : section + 1;
        if (next < 0 || next == sections.Count)
            return null;

        return new ItemDrop(taskId, sections[next].Id, isUp ? sections[next].Tasks.Count + 1 : 1);
    }

    /// <summary>How many places a dropped section moves among the named ones.</summary>
    public static int PlacesMoved(this IEnumerable<SectionView> sections, ItemDrop drop) => drop.Position - 1 - sections.NamedIds().IndexOf(drop.ItemId);

    /// <summary>Whether a named section has another <paramref name="places" /> away to change places with.</summary>
    public static bool CanMove(this IEnumerable<SectionView> sections, long sectionId, int places)
    {
        List<long> ids = sections.NamedIds();
        int place = ids.IndexOf(sectionId) + places;
        return place >= 0 && place < ids.Count;
    }

    /// <summary>The first of <paramref name="sections" /> a page shows, where a task goes that is added beside them all: no section only while it holds tasks; null for none.</summary>
    public static SectionView? FirstShown(this IEnumerable<SectionView> sections) => sections.FirstOrDefault(section => section.Id is not null || section.Tasks.Count > 0);

    private static List<long> NamedIds(this IEnumerable<SectionView> sections) => sections.Where(section => section.Id is not null).Select(section => section.Id!.Value).ToList();
}
