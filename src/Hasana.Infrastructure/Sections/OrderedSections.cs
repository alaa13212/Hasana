using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Domain.Positions;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Sections;

/// <summary>The ordered sections of one owner and the items in them or in none: reading, moving items, removing a section.</summary>
internal sealed class OrderedSections<TSection, TItem>(IQueryable<TSection> sections, IQueryable<TItem> items, Expression<Func<TItem, long>> itemId, Func<TItem, long> idOf)
    where TSection : class, ISection
    where TItem : class, ISectioned
{
    private readonly Func<TItem, long> _idOf = idOf;

    /// <summary>The owner's sections in order, tracked.</summary>
    public async Task<List<TSection>> ReadAsync(CancellationToken cancellationToken) =>
        await sections.OrderBy(section => section.Position).ThenBy(section => section.Id).ToListAsync(cancellationToken);

    /// <summary>Refuses with <see cref="Refusal.UnknownSection" /> unless <paramref name="sectionId" /> is no section or one of the owner's.</summary>
    public async Task RequireAsync(long? sectionId, CancellationToken cancellationToken)
    {
        if (sectionId is { } id && !await sections.AnyAsync(section => section.Id == id, cancellationToken))
            throw new RefusedException(Refusal.UnknownSection);
    }

    /// <summary>The place after the last item of <paramref name="sectionId" />.</summary>
    public async Task<int> NextPlaceAsync(long? sectionId, CancellationToken cancellationToken) =>
        await items.Where(item => item.SectionId == sectionId).NextPlaceAsync(cancellationToken);

    /// <summary>As <see cref="MoveTogetherAsync" /> for one item; false when it stays where it was.</summary>
    public async Task<bool> MoveAsync(TItem item, INeighbourMove move, CancellationToken cancellationToken) =>
        (await MoveTogetherAsync([item], move, cancellationToken)).Count > 0;

    /// <summary>
    ///     Puts <paramref name="moving" />, at least one, one after another where <paramref name="move" /> says, numbers the section they land in and closes the gaps in those they
    ///     left, reading each section once; answers those that did not stay where they were. Refuses with <see cref="Refusal.UnknownSection" /> and
    ///     <see cref="Refusal.NeighbourNotInSection" />.
    /// </summary>
    public async Task<IReadOnlyList<TItem>> MoveTogetherAsync(IReadOnlyList<TItem> moving, INeighbourMove move, CancellationToken cancellationToken)
    {
        await RequireAsync(move.SectionId, cancellationToken);
        long?[] sectionIds = moving.Select(item => item.SectionId).Append(move.SectionId).Distinct().ToArray();
        HashSet<long> movingIds = moving.Select(_idOf).ToHashSet();
        List<TItem> reached = await items.Where(item => sectionIds.Contains(item.SectionId)).OrderBy(item => item.Position).ThenBy(itemId).ToListAsync(cancellationToken);
        ILookup<long?, TItem> staying = reached.Where(item => !movingIds.Contains(_idOf(item))).ToLookup(item => item.SectionId);
        IReadOnlyList<TItem> moved = staying[move.SectionId].ToList().MoveInto(moving, new SectionPlace<TItem>(move, _idOf));
        foreach (long? left in sectionIds.Where(sectionId => sectionId != move.SectionId))
            PositionedList.Number(staying[left]);

        return moved;
    }

    /// <summary>Numbers the section <paramref name="left" /> sat in without it, closing its gap.</summary>
    public async Task CloseGapAsync(TItem left, CancellationToken cancellationToken)
    {
        long leftId = _idOf(left);
        List<TItem> inSection = await items.Where(item => item.SectionId == left.SectionId).OrderBy(item => item.Position).ThenBy(itemId).ToListAsync(cancellationToken);
        PositionedList.Number(inSection.Where(item => _idOf(item) != leftId));
    }

    /// <summary>Takes <paramref name="section" /> out of <paramref name="ordered" />, closes its gap and moves what it held to no section.</summary>
    public async Task RemoveAsync(List<TSection> ordered, TSection section, CancellationToken cancellationToken)
    {
        List<TItem> affected = await items.Where(item => item.SectionId == section.Id || item.SectionId == null)
            .OrderBy(item => item.Position).ThenBy(itemId).ToListAsync(cancellationToken);
        ordered.RemoveSection(section, affected);
    }
}
