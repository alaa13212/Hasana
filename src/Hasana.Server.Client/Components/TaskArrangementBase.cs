using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Components;

/// <summary>A project's tasks laid out by section, as a list or a board, whose editors drag a task to another place.</summary>
public abstract class TaskArrangementBase : ActingComponentBase, IAsyncDisposable
{
    protected const string DONE_KEY = "done";

    private IAsyncDisposable? _dragging;
    private string _dropLists = string.Empty;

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
    protected IEnumerable<ProjectSectionView> ShownSections =>
        Shown.Sections.Where(section => section.Id is not null || section.Tasks.Count > 0 || Detail.Sections.Count == 1);

    [Inject]
    private ITaskHomeService HomeService { get; set; } = null!;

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
        string dropLists = Detail.CanEdit ? string.Join(',', ShownSections.Select(section => KeyOf(section.Id))) : string.Empty;
        if (dropLists == _dropLists)
            return;

        _dropLists = dropLists;
        if (_dragging is not null)
            await _dragging.DisposeAsync();

        _dragging = dropLists.Length == 0 ? null : await Dragging.EnableAsync(Root, DropAsync);
    }

    /// <summary>Moves a task to the place it was dropped in.</summary>
    protected Task MoveAsync(ItemDrop drop) => ActAsync(() => HomeService.MoveTaskAsync(FormFor(drop), CancellationToken.None));

    private Task DropAsync(ItemDrop drop) => InvokeAsync(() => MoveAsync(drop));

    /// <summary>The move a drop asks, naming the task shown that it lands before, or else the one it lands after.</summary>
    private MoveTaskForm FormFor(ItemDrop drop)
    {
        List<TaskRow> others = Shown.Sections.Single(section => section.Id == drop.SectionId).Tasks.Where(task => task.Id != drop.ItemId).ToList();
        bool isPastLast = drop.Position > others.Count;
        TaskRow? neighbour = isPastLast ? others.LastOrDefault() : others[drop.Position - 1];
        return new MoveTaskForm
        {
            TaskId = drop.ItemId,
            ProjectId = Detail.Id,
            SectionId = drop.SectionId,
            NeighbourId = neighbour?.Id,
            IsAfterNeighbour = isPastLast && neighbour is not null,
        };
    }
}
