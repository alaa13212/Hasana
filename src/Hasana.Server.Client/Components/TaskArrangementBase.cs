using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Selecting;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Components;

/// <summary>A project's tasks laid out by section, as a list or a board, whose editors drag a task to another place.</summary>
public abstract class TaskArrangementBase : SectionArrangementBase
{
    protected const string DONE_KEY = "done";

    /// <summary>What the element ids of a project's sections start with.</summary>
    protected const string SECTION_PREFIX = "section-";

    /// <summary>The element id of the dialog that names the Rules a section is used by.</summary>
    protected const string SECTION_USES_ID = "section-rules";

    /// <summary>The id told to the last task or section added here, until the server gave it one of its own.</summary>
    private long _lastAddingId;

    /// <summary>The project whose tasks are laid out.</summary>
    [Parameter, EditorRequired]
    public ProjectDetail Detail { get; set; } = null!;

    /// <summary>What shows the changes made here at once.</summary>
    [Parameter, EditorRequired]
    public ShownWithChanges<ProjectDetail> Changes { get; set; } = null!;

    /// <summary>Whether the closed tasks sit in one Done group instead of their sections.</summary>
    [Parameter]
    public bool IsDoneGrouped { get; set; }

    /// <summary>The filter that narrows the tasks, as the page's address writes it; null for none.</summary>
    [Parameter]
    public string? FilterText { get; set; }

    /// <summary>The id of the task open beside the layout; null for none.</summary>
    [Parameter]
    public long? OpenTaskId { get; set; }

    /// <summary>Runs with a task's id when the person opens it from its row or card.</summary>
    [Parameter]
    public EventCallback<long> OnOpen { get; set; }

    /// <summary>Runs with a task and the status the person moves it to from its row or card.</summary>
    [Parameter]
    public EventCallback<(TaskRow Task, WorkStatus Status)> OnStatus { get; set; }

    /// <summary>Whether a filter narrows the tasks.</summary>
    protected bool IsFiltered => FilterText is not null;

    /// <summary>The sections with the tasks they show, and the Done group's.</summary>
    protected DoneSplit Shown => DoneSplit.Of(Detail.Sections, IsDoneGrouped);

    [Inject]
    protected IStringLocalizer<Strings> Localizer { get; set; } = null!;

    [Inject]
    protected IProjectService ProjectService { get; set; } = null!;

    /// <summary>The rows or cards as Shortcuts and a Selection act on them.</summary>
    protected RowHighlight Highlight { get; set; } = null!;

    /// <summary>What reads the reader's rights to the rows or cards.</summary>
    protected TaskRowEditing? Editing { get; set; }

    /// <summary>The read the tasks came with, whatever was changed here since.</summary>
    protected object Source => Changes.Read ?? Detail;

    /// <summary>Every task of the project.</summary>
    protected IEnumerable<TaskRow> AllTasks => Detail.Sections.SelectMany(section => section.Tasks);

    /// <summary>The page as a Selection on it moves between its sections.</summary>
    protected SelectionPlace Place => SelectionPlace.Of(Detail, Localizer["NoSection"]);

    /// <summary>Names the Rules that use a section before it is removed.</summary>
    protected RuleUseGuard SectionUses { get; set; } = null!;

    /// <summary>Whether Shortcuts move a task on into the section above or below its own.</summary>
    protected abstract bool CanMovePastSection { get; }

    /// <summary>The organisation's working calendar; null while it is read.</summary>
    [CascadingParameter]
    protected WorkingCalendar? Calendar { get; set; }

    [CascadingParameter]
    private SignedInPerson? Me { get; set; }

    [Inject]
    private ITaskHomeService HomeService { get; set; } = null!;

    [Inject]
    private ITaskService TaskService { get; set; } = null!;

    [Inject]
    private ISelection Selection { get; set; } = null!;

    [Inject]
    private ISelectionService Selections { get; set; } = null!;

    protected override IReadOnlyList<SectionView> Sections => Detail.Sections;

    protected override IReadOnlyList<SectionView> ShownSections =>
        Shown.Sections.Where(section => section.Id is not null || section.Tasks.Count > 0 || Detail.Sections.Count == 1).ToList();

    protected override IReadOnlyList<SectionView> DropSections => Shown.Sections;

    protected override bool CanArrange => Detail.CanEdit;

    protected override string SectionIdPrefix => SECTION_PREFIX;

    protected override string ItemHandlePrefix => "task-handle-";

    protected override long OwnerId => Detail.Id;

    protected override SectionCalls Calls => new(
        (form, cancellationToken) => Changes.MakeAsync(detail => detail.WithSectionRenamed(form), () => ProjectService.RenameSectionAsync(form, cancellationToken)),
        (form, cancellationToken) => Changes.MakeAsync(detail => detail.WithSectionMoved(form), () => ProjectService.MoveSectionAsync(form, cancellationToken)));

    /// <summary>Puts the cursor in the add-task row of the first section shown.</summary>
    public async Task BeginAddAsync()
    {
        if (ShownSections.FirstOrDefault() is not { } first)
            return;

        await ShowSectionAsync(first);
        await Elements.FocusAsync(QuickAdd.InputIdOf(first.Id));
    }

    /// <summary>Shows <paramref name="task" /> at the end of its section at once and adds it; whether it was accepted.</summary>
    protected async Task<bool> AddTaskAsync(AddedTask task)
    {
        TaskRow added = task.RowAs(--_lastAddingId);
        await ActAsync(() => Changes.MakeAsync(detail => detail.WithTaskAdded(task.Form.SectionId, added), () => TaskService.QuickAddAsync(task.Form, CancellationToken.None)));
        return Refusal is null;
    }

    /// <summary>Shows a section named <paramref name="name" /> after the last one at once and adds it.</summary>
    protected Task AddSectionAsync(string name)
    {
        SectionView added = SectionView.BeingAdded(--_lastAddingId, name.Trim());
        return Changes.MakeAsync(detail => detail.WithSectionAdded(added), () => ProjectService.AddSectionAsync(new NewSectionForm { ProjectId = Detail.Id, Name = name }, CancellationToken.None));
    }

    /// <summary>Removes the section with <paramref name="sectionId" /> and <paramref name="name" />, once the person confirms it when Rules use it.</summary>
    protected Task AskToRemoveSectionAsync(long sectionId, string name) =>
        SectionUses.RequestAsync(new RuleUseRemoval(RuleUseQuery.Of(RuleThing.Section, sectionId).In(Detail.Id), name,
            ifUnused => ActAsync(() => Changes.TryMakeAsync(detail => detail.WithSectionRemoved(sectionId),
                () => ifUnused(() => ProjectService.RemoveSectionAsync(new RemoveSectionForm { OwnerId = OwnerId, SectionId = sectionId }, CancellationToken.None))))));

    /// <summary>Brings the add-task row of <paramref name="section" /> into view where the layout can hide it.</summary>
    protected virtual Task ShowSectionAsync(SectionView section) => Task.CompletedTask;

    /// <summary>The id of the task that pressing <paramref name="task" /> opens; null while it is still being added.</summary>
    protected static long? OpenedId(TaskRow task) => task.IsBeingAdded ? null : task.Id;

    /// <summary>Opens <paramref name="task" /> beside the layout, once it was added.</summary>
    protected Task OpenAsync(TaskRow task) => task.IsBeingAdded ? Task.CompletedTask : OnOpen.InvokeAsync(task.Id);

    /// <summary>What the row or card of <paramref name="task" /> holds on the day <paramref name="today" />.</summary>
    protected TaskRowInputs InputsOf(TaskRow task, DateOnly? today) => new(task, Detail.CanEdit, today) { CanComplete = CanComplete(task) };

    /// <summary>Whether the reader may complete <paramref name="task" />: they work on the project, or it is theirs.</summary>
    protected bool CanComplete(TaskRow task) => !task.IsBeingAdded && (Detail.CanEdit || (Me is not null && task.Assignee?.Id == Me.Id));

    /// <summary>The row or card of <paramref name="task" /> as Shortcuts act on it, which stays in its place.</summary>
    protected ShortcutTarget RowOf(string elementId, TaskRow task) => new(elementId, task.Id, () => OnOpen.InvokeAsync(task.Id))
    {
        IsTask = true,
        IsOpen = task.Id == OpenTaskId,
        Tell = () => ToldTask.Of(task, Detail.Id) is { } told ? told with { CanChange = CanComplete(task), Rights = RightsTo(task) } : null,
    };

    /// <summary>What the reader may do to <paramref name="task" /> from its row or card; null while that is not known.</summary>
    protected TaskRowRights? RightsTo(TaskRow task) => Editing?.RightsTo(task);

    /// <summary><paramref name="row" /> as one that editors move while the tasks stand in the order of their sections.</summary>
    protected ShortcutTarget Movable(ShortcutTarget row) =>
        !CanArrange ? row
        : Detail.Sort == TaskSort.Position ? row with { CanMove = true }
        : row with { WhyFixed = Localizer["SortToReorder"].Value };

    /// <summary>Moves a task, and with it the whole Selection when it is one of it, one place up or down among those shown, and shows the section it goes into; where tasks stay in their sections, those of each move within it.</summary>
    protected async Task MoveRowAsync(RowMove move)
    {
        IReadOnlyList<long> movingIds = Selection.MovingWith(move.Id);
        if (movingIds.Count > 1 && !CanMovePastSection)
        {
            await MoveWithinSectionsAsync(movingIds, move.IsUp);
            return;
        }

        List<SectionView> staying = ShownSections.Select(section => section.Without(movingIds.Where(id => id != move.Id))).ToList();
        if (staying.PlaceBeside(move.Id, move.IsUp) is not { } place)
            return;

        SectionView into = staying.First(section => section.Id == place.SectionId);
        if (into.Tasks.All(task => task.Id != move.Id))
        {
            if (!CanMovePastSection)
                return;

            await ShowSectionAsync(into);
        }

        await MoveTogetherAsync(place, staying.NeighbourOf(place, movingIds));
    }

    protected override string DropListName(SectionView section) => section is { Id: null, Tasks.Count: 0 } ? "empty" : base.DropListName(section);

    /// <summary>Moves the dragged task, and with it the whole Selection when the task is one of it.</summary>
    protected override Task DropDraggedAsync(ItemDrop drop) => MoveTogetherAsync(drop, DropSections.NeighbourOf(drop, Selection.MovingWith(drop.ItemId)));

    /// <summary>Moves the tasks with <paramref name="movingIds" /> one place up or down, those of a section together and within it.</summary>
    private Task MoveWithinSectionsAsync(IReadOnlyList<long> movingIds, bool isUp)
    {
        List<SelectionMoveForm> moves = [];
        foreach (SectionView section in ShownSections)
        {
            List<long> together = section.Tasks.Select(task => task.Id).Where(movingIds.Contains).ToList();
            if (together.Count == 0)
                continue;

            long lead = isUp ? together[0] : together[^1];
            SectionView[] staying = [section.Without(together.Where(id => id != lead))];
            if (staying.PlaceBeside(lead, isUp) is { } place)
                moves.Add(MoveOf(new TasksDrop(together, place), staying.NeighbourOf(place, together)));
        }

        return moves.Count == 0 ? Task.CompletedTask : Highlight.ChangeSelectionAsync(() => Task.WhenAll(moves.Select(MakeMoveAsync)));
    }

    private Task MakeMoveAsync(SelectionMoveForm form) => Changes.MakeAsync(detail => detail.WithTasksMoved(form.TaskIds, form), () => Selections.MoveAsync(form, CancellationToken.None));

    /// <summary>Moves a task, and with it the whole Selection when the task is one of it, beside <paramref name="neighbour" />.</summary>
    private Task MoveTogetherAsync(ItemDrop drop, Neighbour neighbour)
    {
        IReadOnlyList<long> taskIds = Selection.MovingWith(drop.ItemId);
        if (taskIds.Count == 1)
            return MoveItemAsync(drop, neighbour);

        SelectionMoveForm form = MoveOf(new TasksDrop(taskIds, drop), neighbour);
        return Highlight.ChangeSelectionAsync(() => MakeMoveAsync(form));
    }

    protected override Task MoveItemAsync(ItemDrop drop, Neighbour neighbour)
    {
        MoveTaskForm form = new() { TaskId = drop.ItemId, ProjectId = Detail.Id, SectionId = drop.SectionId, NeighbourId = neighbour.TaskId, IsAfterNeighbour = neighbour.IsAfter };
        return ActAsync(() => Changes.MakeAsync(detail => detail.WithTasksMoved([form.TaskId], form), () => HomeService.MoveTaskAsync(form, CancellationToken.None)));
    }

    /// <summary>Shows <paramref name="change" /> at once and runs <paramref name="send" />.</summary>
    protected Task ChangeRowAsync(RowChange change, Func<Task> send) => Changes.MakeRowAsync(change, send);

    /// <summary>Shows <paramref name="change" /> of the Selection at once and runs <paramref name="send" />.</summary>
    protected Task ChangeSelectionAsync(SelectionChange change, Func<Task> send) => Changes.MakeAsync(detail => detail.WithSelection(change), send);

    /// <summary>The move of the tasks of <paramref name="tasks" /> together beside <paramref name="neighbour" />.</summary>
    private SelectionMoveForm MoveOf(TasksDrop tasks, Neighbour neighbour) =>
        new() { TaskIds = [.. tasks.Ids], ProjectId = Detail.Id, SectionId = tasks.Drop.SectionId, IsDropped = true, NeighbourId = neighbour.TaskId, IsAfterNeighbour = neighbour.IsAfter };

    /// <summary>Tasks that go together where one of them is dropped.</summary>
    private readonly record struct TasksDrop(IReadOnlyList<long> Ids, ItemDrop Drop);
}
