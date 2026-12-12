using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Domain.Positions;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Changes to ordered sections and to what they hold.</summary>
internal static class SectionListExtensions
{
    /// <summary>The section with <paramref name="sectionId" />; refuses with <see cref="Refusal.UnknownSection" />.</summary>
    public static T Require<T>(this IReadOnlyList<T> sections, long sectionId) where T : class, ISection =>
        sections.SingleOrDefault(section => section.Id == sectionId) ?? throw new RefusedException(Refusal.UnknownSection);

    /// <summary>Moves <paramref name="section" /> by <paramref name="places" />, stopping at either end, and numbers the list; false when it stays where it was.</summary>
    public static bool Move<T>(this List<T> sections, T section, int places) where T : class, ISection
    {
        int from = sections.IndexOf(section);
        int to = (int)Math.Clamp((long)from + places, 0, sections.Count - 1);
        sections.RemoveAt(from);
        sections.Insert(to, section);
        PositionedList.Number(sections);
        return to != from;
    }

    /// <summary>Moves what a removed section holds to no section, after what is already there, in the same order.</summary>
    public static void MoveToNoSection<T>(this IReadOnlyList<T> held, IReadOnlyList<T> loose) where T : class, ISectioned
    {
        foreach (T item in held)
            item.SectionId = null;

        PositionedList.Number(loose.Concat(held));
    }

    /// <summary>
    ///     The index <paramref name="move" /> takes among <paramref name="others" />, every other item of the section in order:
    ///     beside its neighbour, else the lookup's unnamed place. Refuses with <see cref="Refusal.NeighbourNotInSection" />.
    /// </summary>
    public static int PlaceFor<T>(this List<T> others, INeighbourMove move, NeighbourLookup<T> lookup)
    {
        if (move.NeighbourId is not { } neighbourId)
            return lookup.UnnamedPlace;

        int neighbour = others.FindIndex(other => lookup.IdOf(other) == neighbourId);
        if (neighbour < 0)
            throw new RefusedException(Refusal.NeighbourNotInSection);

        return move.IsAfterNeighbour ? neighbour + 1 : neighbour;
    }
}
