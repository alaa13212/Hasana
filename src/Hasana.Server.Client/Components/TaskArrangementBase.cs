using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Localisation;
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

    /// <summary>The sections with the tasks they show, and the Done group's.</summary>
    protected DoneSplit Shown => DoneSplit.Of(Detail.Sections, IsDoneGrouped);

    [Inject]
    protected IStringLocalizer<Strings> Localizer { get; set; } = null!;

    /// <summary>Whether Shortcuts move a task on into the section above or below its own.</summary>
    protected abstract bool CanMovePastSection { get; }

    [Inject]
    private ITaskHomeService HomeService { get; set; } = null!;

    [Inject]
    private IProjectService ProjectService { get; set; } = null!;

    protected override IReadOnlyList<SectionView> Sections => Detail.Sections;

    protected override IReadOnlyList<SectionView> ShownSections =>
        Shown.Sections.Where(section => section.Id is not null || section.Tasks.Count > 0 || Detail.Sections.Count == 1).ToList();

    protected override IReadOnlyList<SectionView> DropSections => Shown.Sections;

    protected override bool CanArrange => Detail.CanEdit;

    protected override string SectionIdPrefix => SECTION_PREFIX;

    protected override string ItemHandlePrefix => "task-handle-";

    protected override long OwnerId => Detail.Id;

    protected override SectionCalls Calls => new(ProjectService.RenameSectionAsync, ProjectService.MoveSectionAsync, ProjectService.RemoveSectionAsync);

    /// <summary>Puts the cursor in the add-task row of the first section shown.</summary>
    public async Task BeginAddAsync()
    {
        if (ShownSections.FirstOrDefault() is not { } first)
            return;

        await ShowSectionAsync(first);
        await Elements.FocusAsync(QuickAdd.InputIdOf(first.Id));
    }

    /// <summary>Brings the add-task row of <paramref name="section" /> into view where the layout can hide it.</summary>
    protected virtual Task ShowSectionAsync(SectionView section) => Task.CompletedTask;

    /// <summary>The row or card of <paramref name="task" /> as Shortcuts act on it, which stays in its place.</summary>
    protected ShortcutTarget RowOf(string elementId, TaskRow task) => new(elementId, task.Id, () => OnOpen.InvokeAsync(task.Id)) { IsTask = true, IsOpen = task.Id == OpenTaskId };

    /// <summary><paramref name="row" /> as one that editors move while the tasks stand in the order of their sections.</summary>
    protected ShortcutTarget Movable(ShortcutTarget row) =>
        !CanArrange ? row
        : Detail.Sort == TaskSort.Position ? row with { CanMove = true }
        : row with { WhyFixed = Localizer["SortToReorder"].Value };

    /// <summary>Moves a task one place up or down among those shown, and shows the section it goes into.</summary>
    protected async Task MoveRowAsync(RowMove move)
    {
        if (ShownSections.PlaceBeside(move.Id, move.IsUp) is not { } place)
            return;

        SectionView into = ShownSections.First(section => section.Id == place.SectionId);
        if (into.Tasks.All(task => task.Id != move.Id))
        {
            if (!CanMovePastSection)
                return;

            await ShowSectionAsync(into);
        }

        await DropItemAsync(place);
    }

    protected override string DropListName(SectionView section) => section is { Id: null, Tasks.Count: 0 } ? "empty" : base.DropListName(section);

    protected override Task MoveItemAsync(ItemDrop drop, Neighbour neighbour)
    {
        MoveTaskForm form = new() { TaskId = drop.ItemId, ProjectId = Detail.Id, SectionId = drop.SectionId, NeighbourId = neighbour.TaskId, IsAfterNeighbour = neighbour.IsAfter };
        return ActAsync(() => HomeService.MoveTaskAsync(form, CancellationToken.None));
    }
}
