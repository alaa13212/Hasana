using System.Linq.Expressions;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Domain.Positions;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Sections;

/// <summary>The ordered sections of one owner and the items in them or in none: reading, moving items, removing a section.</summary>
internal sealed class OrderedSections<TSection, TItem>(IQueryable<TSection> sections, IQueryable<TItem> items, Expression<Func<TItem, long>> itemId)
    where TSection : class, ISection
    where TItem : class, ISectioned
{
    private readonly Func<TItem, long> _idOf = itemId.Compile();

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

    /// <summary>
    ///     Puts <paramref name="item" /> where <paramref name="move" /> says, numbers the section it lands in and closes the gap in the one it
    ///     left; false when it stays where it was. Refuses with <see cref="Refusal.UnknownSection" /> and
    ///     <see cref="Refusal.NeighbourNotInSection" />.
    /// </summary>
    public async Task<bool> MoveAsync(TItem item, INeighbourMove move, CancellationToken cancellationToken)
    {
        await RequireAsync(move.SectionId, cancellationToken);
        long? from = item.SectionId;
        List<TItem> target = await OthersInAsync(move.SectionId, item, cancellationToken);
        bool isMoved = target.MoveInto(item, new SectionPlace<TItem>(move, _idOf));
        if (from != move.SectionId)
            await CloseGapAsync(from, item, cancellationToken);

        return isMoved;
    }

    /// <summary>Numbers the section <paramref name="left" /> sat in without it, closing its gap.</summary>
    public async Task CloseGapAsync(TItem left, CancellationToken cancellationToken) =>
        await CloseGapAsync(left.SectionId, left, cancellationToken);

    /// <summary>Takes <paramref name="section" /> out of <paramref name="ordered" />, closes its gap and moves what it held to no section.</summary>
    public async Task RemoveAsync(List<TSection> ordered, TSection section, CancellationToken cancellationToken)
    {
        List<TItem> affected = await items.Where(item => item.SectionId == section.Id || item.SectionId == null)
            .OrderBy(item => item.Position).ThenBy(itemId).ToListAsync(cancellationToken);
        ordered.RemoveSection(section, affected);
    }

    private async Task CloseGapAsync(long? sectionId, TItem left, CancellationToken cancellationToken) =>
        PositionedList.Number(await OthersInAsync(sectionId, left, cancellationToken));

    private async Task<List<TItem>> OthersInAsync(long? sectionId, TItem except, CancellationToken cancellationToken)
    {
        long exceptId = _idOf(except);
        List<TItem> inSection = await items.Where(item => item.SectionId == sectionId).OrderBy(item => item.Position).ThenBy(itemId).ToListAsync(cancellationToken);
        return inSection.Where(item => _idOf(item) != exceptId).ToList();
    }
}
