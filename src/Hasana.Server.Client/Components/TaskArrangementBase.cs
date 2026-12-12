using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A project's tasks laid out by section, as a list or a board, whose editors drag a task to another place.</summary>
public abstract class TaskArrangementBase : ActingComponentBase, IAsyncDisposable
{
    protected const string DONE_KEY = "done";

    /// <summary>What the element ids of a project's sections start with.</summary>
    protected const string SECTION_PREFIX = "section-";

    private ListDragging? _dragging;

    /// <summary>The project whose tasks are laid out.</summary>
    [Parameter, EditorRequired]
    public ProjectDetail Detail { get; set; } = null!;

    /// <summary>Whether the closed tasks sit in one Done group instead of their sections.</summary>
    [Parameter]
    public bool IsDoneGrouped { get; set; }

    /// <summary>The id of the task open beside the layout; null for none.</summary>
    [Parameter]
    public long? OpenTaskId { get; set; }

    /// <summary>Runs with a task's id when the person opens it from its row or card.</summary>
    [Parameter]
    public EventCallback<long> OnOpen { get; set; }

    /// <summary>Runs with a task's id when the person opens it from its name.</summary>
    [Parameter]
    public EventCallback<long> OnOpenName { get; set; }

    /// <summary>Runs with a task and the status the person moves it to from its row or card.</summary>
    [Parameter]
    public EventCallback<(TaskRow Task, WorkStatus Status)> OnStatus { get; set; }

    /// <summary>The element that holds every drop list.</summary>
    protected ElementReference Root { get; set; }

    /// <summary>The sections with the tasks they show, and the Done group's.</summary>
    protected DoneSplit Shown => DoneSplit.Of(Detail.Sections, IsDoneGrouped);

    /// <summary>The sections shown: all of them but the one for tasks in no section when it is empty beside named ones.</summary>
    protected IEnumerable<SectionView> ShownSections =>
        Shown.Sections.Where(section => section.Id is not null || section.Tasks.Count > 0 || Detail.Sections.Count == 1);

    [Inject]
    protected IBrowserElements Elements { get; set; } = null!;

    [Inject]
    private ITaskHomeService HomeService { get; set; } = null!;

    [Inject]
    private IProjectService ProjectService { get; set; } = null!;

    [Inject]
    private IBrowserDragging Dragging { get; set; } = null!;

    public async ValueTask DisposeAsync()
    {
        if (_dragging is not null)
            await _dragging.DisposeAsync();

        GC.SuppressFinalize(this);
    }

    /// <summary>What names the group of a section in element ids.</summary>
    protected static string KeyOf(long? sectionId) => sectionId?.ToString() ?? "none";

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        _dragging ??= new ListDragging(Dragging, DropAsync);
        await _dragging.FollowAsync(Root, Detail.CanEdit ? string.Join(',', ShownSections.Select(ListNameOf)) : string.Empty);
    }

    /// <summary>Moves a task to the place it was dropped in.</summary>
    protected Task MoveAsync(ItemDrop drop) => ActAsync(() => HomeService.MoveTaskAsync(FormFor(drop), CancellationToken.None));

    protected Task RenameSectionAsync(RenameSectionForm form) => ProjectService.RenameSectionAsync(form, CancellationToken.None);

    protected Task RemoveSectionAsync(long sectionId) =>
        ActAsync(() => ProjectService.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Detail.Id, SectionId = sectionId }, CancellationToken.None));

    /// <summary>Moves a section one place with the arrow keys on its handle and keeps the handle focused.</summary>
    protected async Task NudgeSectionAsync(long sectionId, int places)
    {
        if (!Detail.Sections.CanMove(sectionId, places))
            return;

        await MoveSectionAsync(sectionId, places);
        await Elements.FocusAsync(SectionHeading.HandleIdOf(SECTION_PREFIX, sectionId));
    }

    /// <summary>What names a section's drop list, which is drawn anew as the tasks in no section come and go.</summary>
    private static string ListNameOf(SectionView section) => section is { Id: null, Tasks.Count: 0 } ? "empty" : KeyOf(section.Id);

    private Task MoveSectionAsync(long sectionId, int places) =>
        ActAsync(() => ProjectService.MoveSectionAsync(new MoveSectionForm { OwnerId = Detail.Id, SectionId = sectionId, Places = places }, CancellationToken.None));

    private Task DropAsync(ItemDrop drop) => InvokeAsync(() => drop.IsSection ? MoveSectionAsync(drop.ItemId, Detail.Sections.PlacesMoved(drop)) : MoveAsync(drop));

    private MoveTaskForm FormFor(ItemDrop drop)
    {
        Neighbour neighbour = Shown.Sections.NeighbourOf(drop);
        return new MoveTaskForm
        {
            TaskId = drop.ItemId,
            ProjectId = Detail.Id,
            SectionId = drop.SectionId,
            NeighbourId = neighbour.TaskId,
            IsAfterNeighbour = neighbour.IsAfter,
        };
    }
}
