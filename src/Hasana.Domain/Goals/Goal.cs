using System.ComponentModel.DataAnnotations;
using Hasana.Domain.Comments;
using Hasana.Domain.Deletion;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Goals;

/// <summary>A result aimed for in a period, belonging to one team, or to none as an Organisation goal.</summary>
[Index(nameof(TeamId))]
[Index(nameof(OwnerId))]
[Index(nameof(ImportLoadId), nameof(AsanaGid))]
public sealed class Goal : DeletableBase, INamed, IDescribed, ISearchable, IImported
{
    private GoalPeriod _period = null!;
    private StatusCadence _statusCadence = StatusCadence.Monthly;

    public long Id { get; set; }

    [StringLength(DisplayName.MAX_LENGTH)] public string Name { get; set; } = string.Empty;

    /// <summary>Who may read the goal.</summary>
    public ItemVisibility Visibility { get; set; }

    /// <summary>The id of the team the goal belongs to; null for an Organisation goal.</summary>
    public long? TeamId { get; set; }

    /// <summary>The id of the Goal owner; null for none.</summary>
    public long? OwnerId { get; set; }

    /// <summary>The Goal period.</summary>
    public GoalPeriod Period
    {
        get => _period;
        init => _period = value;
    }

    /// <summary>How often the goal owes a Status update while it is open.</summary>
    public StatusCadence StatusCadence
    {
        get => _statusCadence;
        init => _statusCadence = value;
    }

    /// <summary>When the Status cadence last started: at creation, by a change, or on reopening or restoring the goal.</summary>
    public DateTimeOffset StatusCadenceSetAt { get; private set; }

    /// <summary>When what the goal's reminders follow last changed; a due day before then is not reminded of.</summary>
    public DateTimeOffset RemindersSetAt { get; private set; }

    /// <summary>The due day of the last Status update a reminder asked for; null for none.</summary>
    public DateOnly? UpdateRemindedFor { get; private set; }

    /// <summary>The last day of the last Goal period whose end was reminded of; null for none.</summary>
    public DateOnly? PeriodRemindedOf { get; private set; }

    /// <summary>When the end of a Goal period was last reminded of; null for never.</summary>
    public DateTimeOffset? PeriodRemindedAt { get; private set; }

    /// <summary>The goal's description as stored: Rich text whose mentions name their items by id.</summary>
    [StringLength(TaskItem.MAX_DESCRIPTION_LENGTH)] public string Description { get; private set; } = string.Empty;

    /// <summary>How many times the description was written.</summary>
    public int DescriptionVersion { get; private set; }

    /// <summary>The last save of the description that an editor numbered.</summary>
    public SaveTurn DescriptionTurn { get; set; } = new();

    /// <summary>How the goal is measured.</summary>
    public GoalMeasure Measure { get; private set; } = GoalMeasure.NONE;

    /// <summary>The number of the goal's progress line, one more for each change of the way it is measured or of the unit.</summary>
    public int Line { get; private set; }

    /// <summary>When the progress line began.</summary>
    public DateTimeOffset LineStartedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The id of the Status update that closed the goal; null while the goal is open.</summary>
    public long? ClosingUpdateId { get; private set; }

    /// <summary>The folded text of the name and the description that search looks in.</summary>
    public string SearchText { get; private set; } = string.Empty;

    /// <summary>The folded text of the name alone.</summary>
    public string NameSearchText { get; private set; } = string.Empty;

    /// <summary>Whether the goal is closed.</summary>
    public bool IsClosed => ClosingUpdateId is not null;

    public long? ImportLoadId { get; set; }

    [StringLength(AsanaImport.MAX_GID_LENGTH)] public string? AsanaGid { get; set; }

    public Team? Team { get; set; }

    public ImportLoad? ImportLoad { get; set; }

    [DeleteBehavior(DeleteBehavior.Restrict)] public Person? Owner { get; set; }

    /// <summary>The people added to the goal, who may read it.</summary>
    public List<GoalMember> Members { get; set; } = new();

    /// <summary>The Status update that closed the goal; null while the goal is open.</summary>
    public GoalStatusUpdate? ClosingUpdate { get; private set; }

    /// <summary>Every Status update posted for the goal.</summary>
    public List<GoalStatusUpdate> StatusUpdates { get; set; } = new();

    /// <summary>Replaces the description.</summary>
    public void Describe(StoredText description)
    {
        Description = description.Value;
        DescriptionVersion++;
    }

    /// <summary>Folds the name and the description into <see cref="SearchText" /> and the name into <see cref="NameSearchText" />.</summary>
    public void UpdateSearchText(IMarkdownText markdown)
    {
        SearchText = SearchFolding.Index(Name, markdown.TextOf(Description));
        NameSearchText = SearchFolding.Index(Name);
    }

    /// <summary>Closes the goal with <paramref name="update" />, whose status is its result.</summary>
    public void Close(GoalStatusUpdate update) => ClosingUpdate = update;

    /// <summary>Opens the goal again at <paramref name="at" />, leaving the Status update that closed it, its reminders starting over then.</summary>
    public void Reopen(DateTimeOffset at)
    {
        ClosingUpdate = null;
        ClosingUpdateId = null;
        StartReminders(at);
    }

    /// <summary>Starts the Status cadence and the goal's reminders at <paramref name="at" />.</summary>
    public void StartReminders(DateTimeOffset at)
    {
        StatusCadenceSetAt = at;
        RemindersSetAt = at;
    }

    /// <summary>Gives the goal another Status cadence, which starts at <paramref name="at" />.</summary>
    public void ReportEvery(StatusCadence cadence, DateTimeOffset at)
    {
        _statusCadence = cadence;
        StartReminders(at);
    }

    /// <summary>Moves the goal to <paramref name="period" /> at <paramref name="at" />.</summary>
    public void MoveTo(GoalPeriod period, DateTimeOffset at)
    {
        _period = period;
        LeavePassedReminders(at);
    }

    /// <summary>Records that <paramref name="reminder" /> is sent at <paramref name="at" />.</summary>
    public void Remind(DueGoalReminder reminder, DateTimeOffset at)
    {
        UpdateRemindedFor = reminder.UpdateDueOn ?? UpdateRemindedFor;
        if (!reminder.IsPeriodEnding)
            return;

        PeriodRemindedOf = Period.EndsOn;
        PeriodRemindedAt = at;
    }

    /// <summary>Leaves out the reminders of due days before <paramref name="at" />.</summary>
    public void LeavePassedReminders(DateTimeOffset at) => RemindersSetAt = at;

    /// <summary>Measures the goal by <paramref name="measure" /> from <paramref name="at" /> on, beginning a new line when the way or the unit is another.</summary>
    public void MeasureBy(GoalMeasure measure, DateTimeOffset at)
    {
        if (!measure.CountsAs(Measure))
        {
            Line++;
            LineStartedAt = at;
        }

        Measure = measure;
    }
}
