using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Hasana.Server.Client.Components;

/// <summary>Sections with the tasks or subtasks they hold, whose editors move sections and items by dragging them or by arrow keys on their handles.</summary>
public abstract class SectionArrangementBase : ActingComponentBase
{
    private ListDragging? _dragging;

    /// <summary>The element that holds every drop list.</summary>
    protected ElementReference Root { get; set; }

    /// <summary>Every section in order, the one for items in no section first.</summary>
    protected abstract IReadOnlyList<SectionView> Sections { get; }

    /// <summary>The sections as they show, which items move between.</summary>
    protected abstract IReadOnlyList<SectionView> ShownSectionList { get; }

    /// <summary>Whether the person moves sections and items.</summary>
    protected abstract bool CanArrange { get; }

    /// <summary>What starts the element ids of the sections.</summary>
    protected abstract string SectionIdPrefix { get; }

    /// <summary>What starts the element id of the handle that drags an item, which ends with the item's id.</summary>
    protected virtual string ItemHandlePrefix => "task-handle-";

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
        await _dragging.FollowAsync(Root, CanArrange ? string.Join(',', ShownSectionList.Select(DropListName)) : string.Empty);
    }

    /// <summary>Moves a section by <paramref name="places" /> among the named ones.</summary>
    protected abstract Task MoveSectionAsync(long sectionId, int places);

    /// <summary>Moves an item to the place it was dropped in, beside <paramref name="neighbour" />.</summary>
    protected abstract Task MoveItemAsync(ItemDrop drop, Neighbour neighbour);

    /// <summary>What names a section's drop list, which is drawn anew as the items in no section come and go.</summary>
    protected virtual string DropListName(SectionView section) => section.Id?.ToString() ?? "none";

    /// <summary>Moves a section one place with the arrow keys on its handle and keeps the handle focused.</summary>
    protected async Task NudgeSectionAsync(long sectionId, int places)
    {
        if (!Sections.CanMove(sectionId, places))
            return;

        await MoveSectionAsync(sectionId, places);
        await Elements.FocusAsync(SectionHeading.HandleIdOf(SectionIdPrefix, sectionId));
    }

    /// <summary>Moves an item one place up or down with the arrow keys on its handle, into the next section at the end of its own, and keeps the handle focused.</summary>
    protected async Task NudgeItemAsync(TaskRow item, KeyboardEventArgs args)
    {
        if (args.Key is not ("ArrowUp" or "ArrowDown") || ShownSectionList.PlaceBeside(item.Id, args.Key == "ArrowUp") is not { } place)
            return;

        await DropItemAsync(place);
        await Elements.FocusAsync(HandleIdOf(item));
    }

    /// <summary>The element id of the handle that drags <paramref name="item" />.</summary>
    protected string HandleIdOf(TaskRow item) => $"{ItemHandlePrefix}{item.Id}";

    private Task DropAsync(ItemDrop drop) => InvokeAsync(() => drop.IsSection ? MoveSectionAsync(drop.ItemId, Sections.PlacesMoved(drop)) : DropItemAsync(drop));

    private Task DropItemAsync(ItemDrop drop) => MoveItemAsync(drop, ShownSectionList.NeighbourOf(drop));
}
