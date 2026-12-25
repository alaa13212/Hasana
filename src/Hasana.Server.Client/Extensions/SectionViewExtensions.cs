using Hasana.Application.Sections;
using Hasana.Server.Client.Browser;

namespace Hasana.Server.Client.Extensions;

/// <summary>Where drops, arrow keys and new tasks go, among sections as they show.</summary>
internal static class SectionViewExtensions
{
    /// <summary>The task shown that a drop lands before, or else the one it lands after; one of <paramref name="movingIds" />, which move with the item, is neither.</summary>
    public static Neighbour NeighbourOf(this IEnumerable<SectionView> sections, ItemDrop drop, IReadOnlyList<long> movingIds)
    {
        List<long> shown = sections.Single(section => section.Id == drop.SectionId).Tasks.Select(task => task.Id).ToList();
        if (shown.TaskAfter(drop, movingIds) is { } next)
            return new Neighbour(next, false);

        long? last = shown.Where(id => id != drop.ItemId && !movingIds.Contains(id)).Select(id => (long?)id).LastOrDefault();
        return new Neighbour(last, last is not null);
    }

    /// <summary>The first of <paramref name="shownIds" /> after the place of a drop that does not move with the item; null when it lands last.</summary>
    public static long? TaskAfter(this IEnumerable<long> shownIds, ItemDrop drop, IReadOnlyList<long> movingIds) =>
        shownIds.Where(id => id != drop.ItemId).Skip(drop.Position - 1).Where(id => !movingIds.Contains(id)).Select(id => (long?)id).FirstOrDefault();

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
