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
    ///     Puts <paramref name="moving" />, at least one, one after another where <paramref name="place" /> says among <paramref name="others" />, every other item there in
    ///     order, and numbers them; answers those that did not stay where they were.
    /// </summary>
    public static IReadOnlyList<T> MoveInto<T>(this List<T> others, IReadOnlyList<T> moving, SectionPlace<T> place) where T : class, ISectioned
    {
        List<(T Item, long? SectionId, int Position)> before = moving.Select(item => (item, item.SectionId, item.Position)).ToList();
        int unnamedPlace = before[0].SectionId == place.Move.SectionId ? others.Count(other => other.Position < before[0].Position) : others.Count;
        others.InsertRange(others.PlaceBeside(place) ?? unnamedPlace, moving);
        foreach (T item in moving)
            item.SectionId = place.Move.SectionId;

        PositionedList.Number(others);
        return before.Where(was => was.SectionId != was.Item.SectionId || was.Position != was.Item.Position).Select(was => was.Item).ToList();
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
