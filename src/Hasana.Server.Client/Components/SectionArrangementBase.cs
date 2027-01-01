using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>Sections with the tasks or subtasks they hold, whose editors move sections and items by dragging them or by arrow keys on their handles.</summary>
public abstract class SectionArrangementBase : ActingComponentBase
{
    private ListDragging? _dragging;

    /// <summary>The element that holds every drop list.</summary>
    protected ElementReference Root { get; set; }

    /// <summary>Every section in order, the one for items in no section first.</summary>
    protected abstract IReadOnlyList<SectionView> Sections { get; }

    /// <summary>The sections as they show, which arrow keys move items between.</summary>
    protected abstract IReadOnlyList<SectionView> ShownSections { get; }

    /// <summary>Every section a drop can land in, shown or not.</summary>
    protected virtual IReadOnlyList<SectionView> DropSections => ShownSections;

    /// <summary>Whether the person moves sections and items.</summary>
    protected abstract bool CanArrange { get; }

    /// <summary>What starts the element ids of the sections.</summary>
    protected abstract string SectionIdPrefix { get; }

    /// <summary>What starts the element id of the handle that drags an item, which ends with the item's id.</summary>
    protected abstract string ItemHandlePrefix { get; }

    /// <summary>The id of the project or task that owns the sections.</summary>
    protected abstract long OwnerId { get; }

    /// <summary>The calls that rename, move and remove the owner's sections.</summary>
    protected abstract SectionCalls Calls { get; }

    [Inject]
    protected IBrowserElements Elements { get; set; } = null!;

    [Inject]
    private IBrowserDragging Dragging { get; set; } = null!;

    public override async ValueTask DisposeAsync()
    {
        if (_dragging is not null)
            await _dragging.DisposeAsync();

        await base.DisposeAsync();
    }

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        _dragging ??= new ListDragging(Dragging, DropAsync);
        await _dragging.FollowAsync(Root, CanArrange ? string.Join(',', ShownSections.Select(DropListName)) : string.Empty);
    }

    /// <summary>Moves an item to the place it was dropped in, beside <paramref name="neighbour" />.</summary>
    protected abstract Task MoveItemAsync(ItemDrop drop, Neighbour neighbour);

    /// <summary>What names a section's drop list; the list is drawn anew when the name changes.</summary>
    protected virtual string DropListName(SectionView section) => SectionKeys.Of(section.Id);

    /// <summary>Moves a section by <paramref name="places" /> among the named ones.</summary>
    protected Task MoveSectionAsync(long sectionId, int places) =>
        ActAsync(() => Calls.Move(new MoveSectionForm { OwnerId = OwnerId, SectionId = sectionId, Places = places }, CancellationToken.None));

    protected Task RenameSectionAsync(RenameSectionForm form) => ActAsync(() => Calls.Rename(form, CancellationToken.None));

    /// <summary>Whether <paramref name="section" /> does not show, so that arrow keys move another past it.</summary>
    protected virtual bool IsPassedOver(SectionView section) => false;

    /// <summary>Moves a section past the next one that shows with the arrow keys on its handle and keeps the handle focused.</summary>
    /// <param name="sectionId">The section that moves.</param>
    /// <param name="step">1 for down and -1 for up.</param>
    protected async Task NudgeSectionAsync(long sectionId, int step)
    {
        if (PlacesPast(sectionId, step) is not { } places)
            return;

        await MoveSectionAsync(sectionId, places);
        await Elements.FocusAsync(SectionHeading.HandleIdOf(SectionIdPrefix, sectionId));
    }

    /// <summary>Moves an item one place up or down with the arrow keys on its handle, into the next section at the end of its own, and keeps the handle focused.</summary>
    protected async Task NudgeItemAsync(TaskRow item, int places)
    {
        if (ListsAround(ShownSections, item.Id).PlaceBeside(item.Id, isUp: places < 0) is not { } place)
            return;

        await DropItemAsync(place);
        await ReachItemAsync(item.Id);
        await Elements.FocusAsync(HandleIdOf(item));
    }

    /// <summary>Draws the item with <paramref name="itemId" /> where it is not drawn yet.</summary>
    protected virtual Task ReachItemAsync(long itemId) => Task.CompletedTask;

    /// <summary>The element id of the handle that drags <paramref name="item" />.</summary>
    protected string HandleIdOf(TaskRow item) => $"{ItemHandlePrefix}{item.Id}";

    /// <summary>The <paramref name="sections" /> with only the items that the one with <paramref name="itemId" /> takes its place among.</summary>
    protected virtual IReadOnlyList<SectionView> ListsAround(IReadOnlyList<SectionView> sections, long itemId) => sections;

    /// <summary>Moves an item to the place <paramref name="drop" /> names.</summary>
    protected virtual Task DropItemAsync(ItemDrop drop) => MoveItemAsync(drop, ListsAround(DropSections, drop.ItemId).NeighbourOf(drop, []));

    /// <summary>Moves an item the person dragged to the place <paramref name="drop" /> names.</summary>
    protected virtual Task DropDraggedAsync(ItemDrop drop) => DropItemAsync(drop);

    /// <summary>How many places among the named ones take a section past the next that shows, going by <paramref name="step" />; null when there is none.</summary>
    private int? PlacesPast(long sectionId, int step)
    {
        List<SectionView> named = Sections.Where(section => section.Id is not null).ToList();
        int from = named.FindIndex(section => section.Id == sectionId);
        int place = from + step;
        while (place >= 0 && place < named.Count && IsPassedOver(named[place]))
            place += step;

        return place >= 0 && place < named.Count ? place - from : null;
    }

    private Task DropAsync(ItemDrop drop) => InvokeAsync(() => drop.IsSection ? MoveSectionAsync(drop.ItemId, Sections.PlacesMoved(drop)) : DropDraggedAsync(drop));
}
