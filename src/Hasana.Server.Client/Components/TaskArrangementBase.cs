using Hasana.Application.Projects;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Selections;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Calendar;
using Hasana.Domain.Extensions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Selecting;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Undo;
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

    /// <summary>Those of the tasks added last that the filter then hid.</summary>
    private IReadOnlyList<JustAddedTask> _hidden = [];

    /// <summary>The tasks added last, until the project is read with them; null for none.</summary>
    private UnreadTasks? _unread;

    /// <summary>The sections as they were last parted into groups, with what that was made of; null before that.</summary>
    private (GroupingSource Of, GroupedSections Sections)? _grouped;

    /// <summary>The sections that stay open without a match under the filter: those the person opened, and those a match has left since.</summary>
    private readonly HashSet<long> _keptOpen = [];

    /// <summary>The filter <see cref="_keptOpen" /> was noted under.</summary>
    private string? _keptUnder;

    /// <summary>The completion filter and the window <see cref="_keptOpen" /> was noted under.</summary>
    private (TaskFilter Filter, int WindowDays, DateOnly? Since) _keptCompletion;

    /// <summary>What the project was last read as when that filter was set.</summary>
    private ProjectDetail? _readBefore;

    /// <summary>The project whose tasks are laid out.</summary>
    [Parameter, EditorRequired]
    public ProjectDetail Detail { get; set; } = null!;

    /// <summary>What shows the changes made here at once.</summary>
    [Parameter, EditorRequired]
    public ShownWithChanges<ProjectDetail> Changes { get; set; } = null!;

    /// <summary>Whether the closed tasks sit in one Done group instead of their sections.</summary>
    [Parameter]
    public bool IsDoneGrouped { get; set; }

    /// <summary>What the tasks are grouped by inside each section.</summary>
    [Parameter]
    public TaskGrouping Grouping { get; set; }

    /// <summary>What shows of the tasks' Tags and Custom fields.</summary>
    [Parameter]
    public ShownColumns ShownColumns { get; set; } = ShownColumns.TAGS_ALONE;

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

    /// <summary>The sections with the tasks they show, and the Done group's, in the order of their groups.</summary>
    protected DoneSplit Shown => Grouped.Split;

    [Inject]
    protected IStringLocalizer<Strings> Localizer { get; set; } = null!;

    [Inject]
    protected IProjectService ProjectService { get; set; } = null!;

    /// <summary>The rows or cards as Shortcuts and a Selection act on them.</summary>
    protected RowHighlight Highlight { get; set; } = null!;

    /// <summary>The lists that draw the rows or cards.</summary>
    protected RowLists<TaskRow> Lists { get; } = new();

    /// <summary>What the rows or cards drawn are of.</summary>
    protected object RowsOf => (Detail.Id, Detail.Filter, FilterText);

    /// <summary>What reads the reader's rights to the rows or cards.</summary>
    protected TaskRowEditing? Editing { get; set; }

    /// <summary>The read the tasks came with, whatever was changed here since.</summary>
    protected object Source => Changes.Read ?? Detail;

    /// <summary>Every task of the project.</summary>
    protected IEnumerable<TaskRow> AllTasks => Detail.Sections.SelectMany(section => section.Tasks);

    /// <summary>The page as a Selection on it moves between its sections.</summary>
    protected SelectionPlace Place => SelectionPlace.Of(Detail, Localizer["NoSection"]);

    /// <summary>Names the Rules and Forms that use a section before it is removed.</summary>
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

    [Inject]
    private IShortcuts Shortcuts { get; set; } = null!;

    [Inject]
    private IUndoOffers UndoOffers { get; set; } = null!;

    /// <summary>The sections as they show, parted into groups.</summary>
    private GroupedSections Grouped
    {
        get
        {
            GroupingSource of = new(Detail, IsDoneGrouped, Grouping, Calendar, Calendar?.Today);
            if (_grouped is { } last && last.Of == of)
                return last.Sections;

            GroupedSections sections = new(DoneSplit.Of(Detail.Sections, IsDoneGrouped), new TaskGrouper(Grouping, Localizer) { Field = Detail.GroupField, Calendar = Calendar });
            _grouped = (of, sections);
            return sections;
        }
    }

    /// <summary>Whether the tasks stand in the order of their sections, where a person can move them.</summary>
    private bool IsInSectionOrder => Detail.Sort == TaskSort.Position;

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

    protected override void OnInitialized() => (_keptUnder, _keptCompletion) = (FilterText, CompletionOf(Detail));

    protected override void OnParametersSet()
    {
        SettleUnread();
        NoteMatches();
    }

    /// <summary>Shows <paramref name="task" /> at the end of its section at once and adds it; whether it was accepted.</summary>
    protected async Task<bool> AddTaskAsync(AddedTask task)
    {
        TaskRow added = task.RowAs(--_lastAddingId);
        await NoteAddedAsync(async () =>
        {
            long? addedId = null;
            await ActAsync(() => Changes.MakeAsync(detail => detail.WithTaskAdded(task.Form.SectionId, added), async () => addedId = await TaskService.QuickAddAsync(task.Form, CancellationToken.None)));
            return addedId is { } id ? [new JustAddedTask(id, added.Name, task.Form.SectionId)] : [];
        });
        SettleUnread();
        StateHasChanged();
        return Refusal is null;
    }

    /// <summary>Adds the tasks of pasted lines.</summary>
    protected Task AddLinesAsync(QuickAddManyForm form) => NoteAddedAsync(async () =>
    {
        IReadOnlyList<long> addedIds = await TaskService.QuickAddManyAsync(form, CancellationToken.None);
        return addedIds.Zip(form.Names, (id, name) => new JustAddedTask(id, name, form.SectionId)).ToList();
    });

    /// <summary>Those of the tasks added last to the section with <paramref name="sectionId" /> that the filter hides.</summary>
    protected IReadOnlyList<JustAddedTask> HiddenIn(long? sectionId) => _hidden.Where(task => task.SectionId == sectionId && IsHiddenIn(Detail, task.Id)).ToList();

    /// <summary>Opens the task with <paramref name="taskId" /> from the message that it is hidden, which then goes.</summary>
    protected Task OpenHiddenAsync(long taskId)
    {
        _hidden = [];
        return OnOpen.InvokeAsync(taskId);
    }

    /// <summary>Shows a section named <paramref name="name" /> after the last one at once and adds it.</summary>
    protected Task AddSectionAsync(string name)
    {
        SectionView added = SectionView.BeingAdded(--_lastAddingId, name.Trim());
        return Changes.MakeAsync(detail => detail.WithSectionAdded(added), () => ProjectService.AddSectionAsync(new NewSectionForm { ProjectId = Detail.Id, Name = name }, CancellationToken.None));
    }

    /// <summary>Removes the section with <paramref name="sectionId" /> and <paramref name="name" /> with an offer to put it back, once the person confirms it when Rules or Forms use it.</summary>
    protected Task AskToRemoveSectionAsync(long sectionId, string name) =>
        SectionUses.RequestAsync(new RuleUseRemoval(RuleUseQuery.Of(RuleThing.Section, sectionId).In(Detail.Id), name,
            ifUnused => ActAsync(() => Changes.TryMakeAsync(detail => detail.WithSectionRemoved(sectionId),
                () => ifUnused(() => RemoveSectionAsync(sectionId, name))))));

    /// <summary>Brings the add-task row of <paramref name="section" /> into view where the layout can hide it.</summary>
    protected virtual Task ShowSectionAsync(SectionView section)
    {
        OpenUnmatched([section]);
        StateHasChanged();
        return Task.CompletedTask;
    }

    /// <summary>Whether <paramref name="section" /> is folded away, the filter having found nothing in it.</summary>
    protected bool IsFoldedAway(SectionView section) => section.Id is { } id && IsUnmatched(section) && !_keptOpen.Contains(id);

    /// <summary>Whether a filter is on that no task of <paramref name="section" /> passes, those in the Done group included.</summary>
    protected bool IsUnmatched(SectionView section) =>
        IsFiltered && section is { Id: not null, IsBeingAdded: false } && Detail.Sections.Where(held => held.Id == section.Id).All(held => held.Tasks.Count == 0);

    /// <summary>Opens those of <paramref name="sections" /> that are folded away, until the filter changes.</summary>
    protected void OpenUnmatched(IEnumerable<SectionView> sections) => _keptOpen.UnionWith(sections.Where(IsFoldedAway).Select(section => section.Id!.Value));

    /// <summary>Folds those of <paramref name="sections" /> away again that the filter finds nothing in.</summary>
    protected void FoldUnmatched(IEnumerable<SectionView> sections) => _keptOpen.ExceptWith(sections.Where(IsUnmatched).Select(section => section.Id!.Value));

    /// <summary>The id of the task that pressing <paramref name="task" /> opens; null while it is still being added.</summary>
    protected static long? OpenedId(TaskRow task) => task.IsBeingAdded ? null : task.Id;

    /// <summary>Opens <paramref name="task" /> beside the layout, once it was added.</summary>
    protected Task OpenAsync(TaskRow task) => task.IsBeingAdded ? Task.CompletedTask : OnOpen.InvokeAsync(task.Id);

    /// <summary>What the row or card of <paramref name="task" /> holds on the day <paramref name="today" />.</summary>
    protected TaskRowInputs InputsOf(TaskRow task, DateOnly? today) => new(task, Detail.CanEdit, today) { CanComplete = CanComplete(task), ShownColumns = ShownColumns };

    /// <summary>The groups <paramref name="tasks" />, those of a section shown or of the Done group, stand in; null when they are not grouped.</summary>
    protected IReadOnlyList<TaskGroup>? GroupsOf(IReadOnlyList<TaskRow> tasks) => Grouped.GroupsOf(tasks);

    /// <summary>Whether the reader may complete <paramref name="task" />: they work on the project, or it is theirs.</summary>
    protected bool CanComplete(TaskRow task) => !task.IsBeingAdded && (Detail.CanEdit || (Me is not null && task.Assignee?.Id == Me.Id));

    /// <summary>The row or card of <paramref name="task" /> as Shortcuts act on it, which stays in its place.</summary>
    protected ShortcutTarget RowOf(string elementId, TaskRow task) => new(elementId, task.Id, () => OnOpen.InvokeAsync(task.Id))
    {
        IsTask = true,
        IsOpen = task.Id == OpenTaskId,
        Tell = () => ToldTask.Of(task, Detail.Id) is { } told ? told with { CanChange = CanComplete(task), Rights = RightsTo(task) } : null,
    };

    /// <summary>The element id of the row or card of <paramref name="task" />.</summary>
    protected abstract string ElementIdOf(TaskRow task);

    /// <summary>Whether the row or card with <paramref name="elementId" /> is drawn with that of <paramref name="task" />.</summary>
    protected virtual bool HasRow(TaskRow task, string elementId) => ElementIdOf(task) == elementId;

    /// <summary>Draws the row or card with <paramref name="elementId" /> where it is not drawn yet.</summary>
    protected Task ReachAsync(string elementId) => Lists.ReachAsync(task => HasRow(task, elementId));

    /// <summary>Marks the highlighted and the selected rows or cards among those drawn since.</summary>
    protected void MarkDrawn() => Highlight.MarkDrawn();

    protected override Task ReachItemAsync(long itemId) => Lists.ReachAsync(task => task.Id == itemId);

    /// <summary>What the reader may do to <paramref name="task" /> from its row or card; null while that is not known.</summary>
    protected TaskRowRights? RightsTo(TaskRow task) => Editing?.RightsTo(task);

    /// <summary><paramref name="row" /> as one that editors move while the tasks stand in the order of their sections.</summary>
    protected ShortcutTarget Movable(ShortcutTarget row) =>
        !CanArrange ? row
        : IsInSectionOrder ? row with { CanMove = true }
        : row with { WhyFixed = Localizer["SortToReorder"].Value };

    /// <summary>Moves a task, and with it the whole Selection when it is one of it, one place up or down among those shown, and shows the section it goes into; where tasks stay in their sections, or when those moving from its section are of several groups, those of each section and group move within it.</summary>
    protected async Task MoveRowAsync(RowMove move)
    {
        IReadOnlyList<long> movingIds = Selection.MovingWith(move.Id);
        if (movingIds.Count > 1 && (!CanMovePastSection || AreOfSeveralGroups(movingIds, move.Id)))
        {
            await MoveWithinSectionsAsync(movingIds, move.IsUp);
            return;
        }

        List<SectionView> staying = ListsAround(ShownSections, move.Id).Select(section => section.Without(movingIds.Where(id => id != move.Id))).ToList();
        if (staying.PlaceBeside(move.Id, move.IsUp) is not { } place)
            return;

        SectionView into = staying.First(section => section.Id == place.SectionId);
        if (into.Tasks.All(task => task.Id != move.Id))
        {
            if (!CanMovePastSection)
                return;

            await ShowSectionAsync(ShownSections.First(section => section.Id == into.Id));
        }

        await MoveTogetherAsync(new TasksDrop(LeavingTheirPlace(movingIds, place), place), staying.NeighbourOf(place, movingIds));
    }

    protected override string DropListName(SectionView section)
    {
        string name = section is { Id: null, Tasks.Count: 0 } ? "empty" : IsFoldedAway(section) ? $"away-{base.DropListName(section)}" : base.DropListName(section);
        return GroupsOf(section.Tasks) is { } groups ? $"{name}:{string.Join(':', groups.Select(group => group.Key))}" : name;
    }

    protected override IReadOnlyList<SectionView> ListsAround(IReadOnlyList<SectionView> sections, long itemId) =>
        GroupOf(itemId) is { } group ? sections.Select(section => section.Holding(section.Tasks.Where(task => Grouped.KeyOf(task) == group).ToList())).ToList() : sections;

    /// <summary>Moves the dragged task, and with it the whole Selection when the task is one of it; under another order than that of the sections, only those that come from other sections, and says why when none does. A drop into another group, or below the groups of the task's own section, moves nothing and says why.</summary>
    protected override Task DropDraggedAsync(ItemDrop drop)
    {
        string? group = GroupOf(drop.ItemId);
        if (group is not null && (drop.Group is null ? IsInSection(drop.ItemId, drop.SectionId) : drop.Group != group))
        {
            Shortcuts.Say(Localizer[Grouping.By == TaskGroupBy.CompletedOn ? "GroupedByCompletion" : "GroupToChange"]);
            return Task.CompletedTask;
        }

        IReadOnlyList<SectionView> lists = ListsAround(DropSections, drop.ItemId);
        if (group is not null && drop.Group is null)
            drop = drop with { Position = lists.Single(section => section.Id == drop.SectionId).Tasks.Count + 1 };

        IReadOnlyList<long> movingIds = Selection.MovingWith(drop.ItemId);
        Neighbour neighbour = lists.NeighbourOf(drop, movingIds);
        movingIds = LeavingTheirPlace(movingIds, drop);

        return movingIds.Count == 0 ? SayWhyFixedAsync() : MoveTogetherAsync(new TasksDrop(movingIds, drop with { ItemId = movingIds[0] }), neighbour);
    }

    /// <summary>Moves a task to the place <paramref name="drop" /> names; within its section only in the order of the sections, and says why otherwise.</summary>
    protected override Task DropItemAsync(ItemDrop drop) =>
        !IsInSectionOrder && IsInSection(drop.ItemId, drop.SectionId) ? SayWhyFixedAsync() : base.DropItemAsync(drop);

    /// <summary>Runs <paramref name="add" /> and notes the tasks it added until the project is read with them.</summary>
    private async Task NoteAddedAsync(Func<Task<IReadOnlyList<JustAddedTask>>> add)
    {
        (ProjectDetail? before, string? filterText) = (Changes.Read, FilterText);
        (_hidden, _unread) = ([], null);
        _unread = new UnreadTasks(await add(), before, filterText);
    }

    /// <summary>Notes the sections the filter finds something in, once the project was read with it.</summary>
    private void NoteMatches()
    {
        if (_keptUnder != FilterText)
        {
            (_keptUnder, _readBefore) = (FilterText, Changes.Read);
            _keptOpen.Clear();
        }

        if (_keptCompletion != CompletionOf(Detail))
        {
            _keptCompletion = CompletionOf(Detail);
            _keptOpen.Clear();
        }

        if (IsFiltered && !ReferenceEquals(Changes.Read, _readBefore))
            _keptOpen.UnionWith(Detail.Sections.Where(section => section is { Id: not null, Tasks.Count: > 0 }).Select(section => section.Id!.Value));
    }

    private static (TaskFilter Filter, int WindowDays, DateOnly? Since) CompletionOf(ProjectDetail detail) => (detail.Filter, detail.WindowDays, detail.Since);

    /// <summary>Keeps those of the tasks added last that the filter hides, if the project was read since and the filter is as it was.</summary>
    private void SettleUnread()
    {
        if (_unread is not { } unread || Changes.Read is not { } read || ReferenceEquals(read, unread.Before))
            return;

        _unread = null;
        if (unread.FilterText == FilterText)
            _hidden = unread.Tasks.Where(task => IsHiddenIn(read, task.Id)).ToList();
    }

    /// <summary>Whether a filter is on in <paramref name="detail" /> and the task with <paramref name="taskId" /> is not among its tasks.</summary>
    private bool IsHiddenIn(ProjectDetail detail, long taskId) =>
        (IsFiltered || detail.Filter != TaskFilter.All) && detail.Sections.All(section => section.Tasks.All(task => task.Id != taskId));

    /// <summary>The key of the group the task with <paramref name="taskId" /> falls in; null when nothing is grouped by.</summary>
    private string? GroupOf(long taskId) => AllTasks.FirstOrDefault(task => task.Id == taskId) is { } task ? Grouped.KeyOf(task) : null;

    /// <summary>Those of <paramref name="movingIds" /> that <paramref name="drop" /> of one of them moves: all from other sections, and of those in the section already the ones of the same group while the tasks stand in its order.</summary>
    private List<long> LeavingTheirPlace(IReadOnlyList<long> movingIds, ItemDrop drop)
    {
        string? group = GroupOf(drop.ItemId);
        return movingIds.Where(id => !IsInSection(id, drop.SectionId) || (IsInSectionOrder && GroupOf(id) == group)).ToList();
    }

    /// <summary>Whether those of <paramref name="movingIds" /> in the section shown with <paramref name="taskId" /> fall in more than one group.</summary>
    private bool AreOfSeveralGroups(IReadOnlyList<long> movingIds, long taskId) =>
        ShownSections.First(section => section.Tasks.Any(task => task.Id == taskId)).Tasks.Where(task => movingIds.Contains(task.Id)).Select(Grouped.KeyOf).Distinct().Count() > 1;

    private bool IsInSection(long taskId, long? sectionId) => Detail.Sections.Any(section => section.Id == sectionId && section.Tasks.Any(task => task.Id == taskId));

    /// <summary>Says that tasks move only in the order of their sections.</summary>
    private Task SayWhyFixedAsync()
    {
        Shortcuts.Say(Localizer["SortToReorder"]);
        return Task.CompletedTask;
    }

    /// <summary>Removes a section and offers to put it back.</summary>
    private async Task RemoveSectionAsync(long sectionId, string name)
    {
        RemoveSectionForm form = new() { OwnerId = OwnerId, SectionId = sectionId };
        await ProjectService.RemoveSectionAsync(form, CancellationToken.None);
        UndoOffers.Offer(UndoOffer.OfArrangement(Localizer["SectionRemoved", name.Isolated()], () => ProjectService.RestoreSectionAsync(form, CancellationToken.None)) with { OnUndo = undoing => ReadAfterAsync(undoing, OnChanged.InvokeAsync) });
    }

    /// <summary>Moves the tasks with <paramref name="movingIds" /> one place up or down, those of a section and group together and within it.</summary>
    private Task MoveWithinSectionsAsync(IReadOnlyList<long> movingIds, bool isUp)
    {
        List<SelectionMoveForm> moves = [];
        foreach (SectionView section in ShownSections.SelectMany(ListsIn))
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

    /// <summary>The lists of tasks <paramref name="section" /> shows: itself, or itself with each group alone.</summary>
    private IEnumerable<SectionView> ListsIn(SectionView section) => GroupsOf(section.Tasks)?.Select(group => section.Holding(group.Tasks)) ?? [section];

    private Task MakeMoveAsync(SelectionMoveForm form) => Changes.MakeAsync(detail => detail.WithTasksMoved(form.TaskIds, form), () => Selections.MoveAsync(form, CancellationToken.None));

    /// <summary>Moves <paramref name="tasks" /> together beside <paramref name="neighbour" />.</summary>
    private Task MoveTogetherAsync(TasksDrop tasks, Neighbour neighbour)
    {
        if (tasks.Ids.Count == 1)
            return MoveItemAsync(tasks.Drop, neighbour);

        SelectionMoveForm form = MoveOf(tasks, neighbour);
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

    /// <summary>What the sections are parted into groups by, on the day <paramref name="Today" />.</summary>
    // ReSharper disable NotAccessedPositionalProperty.Local -- comparing two of them reads these.
    private readonly record struct GroupingSource(ProjectDetail Detail, bool IsDoneGrouped, TaskGrouping Grouping, WorkingCalendar? Calendar, DateOnly? Today);
    // ReSharper restore NotAccessedPositionalProperty.Local

    /// <summary>Tasks that go together where one of them is dropped.</summary>
    private readonly record struct TasksDrop(IReadOnlyList<long> Ids, ItemDrop Drop);

    /// <summary>Tasks just added, with the project as it was last read before and the filter it was read with.</summary>
    private sealed record UnreadTasks(IReadOnlyList<JustAddedTask> Tasks, ProjectDetail? Before, string? FilterText);
}
