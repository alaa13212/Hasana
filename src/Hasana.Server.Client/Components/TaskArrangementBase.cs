using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Extensions;
using Microsoft.AspNetCore.Components;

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

    /// <summary>The sections shown: all of them but the one for tasks in no section when it is empty beside named ones.</summary>
    protected IEnumerable<SectionView> ShownSections =>
        Shown.Sections.Where(section => section.Id is not null || section.Tasks.Count > 0 || Detail.Sections.Count == 1);

    [Inject]
    private ITaskHomeService HomeService { get; set; } = null!;

    [Inject]
    private IProjectService ProjectService { get; set; } = null!;

    protected override IReadOnlyList<SectionView> Sections => Detail.Sections;

    protected override IReadOnlyList<SectionView> ShownSectionList => ShownSections.ToList();

    protected override bool CanArrange => Detail.CanEdit;

    protected override string SectionIdPrefix => SECTION_PREFIX;

    /// <summary>What names the group of a section in element ids.</summary>
    protected static string KeyOf(long? sectionId) => sectionId?.ToString() ?? "none";

    protected Task RenameSectionAsync(RenameSectionForm form) => ProjectService.RenameSectionAsync(form, CancellationToken.None);

    protected Task RemoveSectionAsync(long sectionId) =>
        ActAsync(() => ProjectService.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Detail.Id, SectionId = sectionId }, CancellationToken.None));

    protected override string DropListName(SectionView section) => section is { Id: null, Tasks.Count: 0 } ? "empty" : KeyOf(section.Id);

    protected override Task MoveSectionAsync(long sectionId, int places) =>
        ActAsync(() => ProjectService.MoveSectionAsync(new MoveSectionForm { OwnerId = Detail.Id, SectionId = sectionId, Places = places }, CancellationToken.None));

    protected override Task MoveItemAsync(ItemDrop drop, Neighbour neighbour)
    {
        MoveTaskForm form = new() { TaskId = drop.ItemId, ProjectId = Detail.Id, SectionId = drop.SectionId, NeighbourId = neighbour.TaskId, IsAfterNeighbour = neighbour.IsAfter };
        return ActAsync(() => HomeService.MoveTaskAsync(form, CancellationToken.None));
    }
}
