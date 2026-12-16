using Hasana.Application.Refusals;
using Hasana.Domain.Positions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Changes to ordered sections and to what they hold.</summary>
internal static class SectionListExtensions
{
    /// <summary>The section with <paramref name="sectionId" />; refuses with <see cref="Refusal.UnknownSection" />.</summary>
    public static T Require<T>(this IReadOnlyList<T> sections, long sectionId) where T : class, ISection =>
        sections.SingleOrDefault(section => section.Id == sectionId) ?? throw new RefusedException(Refusal.UnknownSection);

    /// <summary>The place after the last of <paramref name="items" />, counting from 1.</summary>
    public static async Task<int> NextPlaceAsync<T>(this IQueryable<T> items, CancellationToken cancellationToken) where T : class, IPositioned =>
        (await items.MaxAsync(item => (int?)item.Position, cancellationToken) ?? 0) + 1;

    /// <summary>Renames <paramref name="section" /> to <paramref name="name" /> trimmed; false when that is its name already.</summary>
    public static bool Rename<T>(this T section, string name) where T : class, ISection
    {
        string trimmed = name.Trim();
        if (trimmed == section.Name)
            return false;

        section.Name = trimmed;
        return true;
    }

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

    /// <summary>
    ///     Takes <paramref name="section" /> out of <paramref name="sections" />, closes its gap and moves what it held to no section, after
    ///     what already sat there. <paramref name="ordered" /> is the items of that section and of no section, in order.
    /// </summary>
    public static void RemoveSection<TSection, TItem>(this List<TSection> sections, TSection section, IReadOnlyList<TItem> ordered)
        where TSection : class, ISection
        where TItem : class, ISectioned
    {
        sections.Remove(section);
        PositionedList.Number(sections);
        List<TItem> held = ordered.Where(item => item.SectionId is not null).ToList();
        held.MoveToNoSection(ordered.Where(item => item.SectionId is null).ToList());
    }

    /// <summary>
    ///     Puts <paramref name="item" /> where <paramref name="place" /> says among <paramref name="others" />, every other item there in order,
    ///     and numbers them; false when it stays where it was.
    /// </summary>
    public static bool MoveInto<T>(this List<T> others, T item, SectionPlace<T> place) where T : class, ISectioned
    {
        long? from = item.SectionId;
        int fromPosition = item.Position;
        int unnamedPlace = from == place.Move.SectionId ? others.Count(other => other.Position < fromPosition) : others.Count;
        others.Insert(others.PlaceBeside(place) ?? unnamedPlace, item);
        item.SectionId = place.Move.SectionId;
        PositionedList.Number(others);
        return from != place.Move.SectionId || fromPosition != item.Position;
    }

    private static void MoveToNoSection<T>(this IReadOnlyList<T> held, IReadOnlyList<T> loose) where T : class, ISectioned
    {
        foreach (T item in held)
            item.SectionId = null;

        PositionedList.Number(loose.Concat(held));
    }

    /// <summary>The index <paramref name="place" /> takes beside its neighbour among <paramref name="others" />; null when it names none.</summary>
    private static int? PlaceBeside<T>(this List<T> others, SectionPlace<T> place)
    {
        if (place.Move.NeighbourId is not { } neighbourId)
            return null;

        int neighbour = others.FindIndex(other => place.IdOf(other) == neighbourId);
        if (neighbour < 0)
            throw new RefusedException(Refusal.NeighbourNotInSection);

        return place.Move.IsAfterNeighbour ? neighbour + 1 : neighbour;
    }
}
