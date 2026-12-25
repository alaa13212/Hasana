using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Hasana.Domain.Attachments;
using Hasana.Domain.Comments;
using Hasana.Domain.Forms;
using Hasana.Domain.Goals;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Drafts;

/// <summary>What one person is writing and has not posted or sent yet, kept for them alone; a person has at most one in a <see cref="DraftPlace" />.</summary>
[Index(nameof(TaskId))]
[Index(nameof(ProjectId))]
[Index(nameof(GoalId))]
[Index(nameof(StatusUpdateId))]
[Index(nameof(DeliverableId))]
[Index(nameof(FormId))]
public sealed class Draft
{
    public const int MAX_TEXT_LENGTH = TaskItem.MAX_DESCRIPTION_LENGTH;

    public long Id { get; set; }

    public long AuthorId { get; set; }

    /// <summary>The id of the task a comment is written on; null for any other draft.</summary>
    public long? TaskId { get; private set; }

    /// <summary>The id of the project a Status update is written for; null for any other draft.</summary>
    public long? ProjectId { get; private set; }

    /// <summary>The id of the goal a Status update is written for; null for any other draft.</summary>
    public long? GoalId { get; private set; }

    /// <summary>The id of the Status update a comment is written on; null for any other draft.</summary>
    public long? StatusUpdateId { get; private set; }

    /// <summary>The id of the deliverable a Verdict is written on; null for any other draft.</summary>
    public long? DeliverableId { get; private set; }

    /// <summary>The id of the Form the answers are to; null for any other draft.</summary>
    public long? FormId { get; private set; }

    /// <summary>The text as Markdown, kept as typed but for the names in its mentions, the boxes of its checklists and unknown picture sizes; the current progress of a Status update.</summary>
    [StringLength(MAX_TEXT_LENGTH)] public string Text { get; private set; } = string.Empty;

    /// <summary>What is next in a Status update, as Markdown kept as <see cref="Text" /> is; empty for any other draft.</summary>
    [StringLength(MAX_TEXT_LENGTH)] public string NextSteps { get; private set; } = string.Empty;

    /// <summary>The title of a Status update as typed; empty for any other draft.</summary>
    [StringLength(DisplayName.MAX_LENGTH)] public string Title { get; set; } = string.Empty;

    /// <summary>The status picked for a project; null for none.</summary>
    public StatusUpdateValue? Value { get; set; }

    /// <summary>The status picked for a goal; null for none.</summary>
    public GoalStatus? GoalStatus { get; set; }

    /// <summary>The answers to a Form as JSON; null for any other draft.</summary>
    [Column(TypeName = "json")]
    public string? Answers { get; set; }

    /// <summary>Whether the task was already closed when the draft was started.</summary>
    public bool IsTaskClosedAtStart { get; set; }

    /// <summary>How many times it was saved.</summary>
    public long Version { get; set; }

    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>The links on the draft.</summary>
    public List<DraftLink> Links { get; set; } = [];

    public Person Author { get; set; } = null!;

    public TaskItem? Task { get; set; }

    public Project? Project { get; set; }

    public Goal? Goal { get; set; }

    public StatusUpdate? StatusUpdate { get; set; }

    public Deliverable? Deliverable { get; set; }

    public Form? Form { get; set; }

    /// <summary>The files uploaded for the draft.</summary>
    public List<Attachment> Attachments { get; set; } = [];

    /// <summary>What the draft is the start of, and where.</summary>
    public DraftPlace Place => this switch
    {
        { TaskId: { } taskId } => DraftPlace.OfComment(taskId),
        { ProjectId: { } projectId } => DraftPlace.OfStatusUpdate(projectId),
        { GoalId: { } goalId } => DraftPlace.OfGoalStatusUpdate(goalId),
        { StatusUpdateId: { } statusUpdateId } => DraftPlace.OfStatusUpdateComment(statusUpdateId),
        { DeliverableId: { } deliverableId } => DraftPlace.OfVerdict(deliverableId),
        { FormId: { } formId } => DraftPlace.OfForm(formId),
        _ => throw new InvalidOperationException("A draft belongs somewhere."),
    };

    /// <summary>An empty draft of the person with <paramref name="authorId" /> in <paramref name="place" />.</summary>
    public static Draft In(DraftPlace place, long authorId) => new()
    {
        AuthorId = authorId,
        TaskId = IdFor(DraftKind.Comment, place),
        ProjectId = IdFor(DraftKind.StatusUpdate, place),
        GoalId = IdFor(DraftKind.GoalStatusUpdate, place),
        StatusUpdateId = IdFor(DraftKind.StatusUpdateComment, place),
        DeliverableId = IdFor(DraftKind.Verdict, place),
        FormId = IdFor(DraftKind.Form, place),
    };

    public void Write(StoredText text, StoredText nextSteps)
    {
        Text = text.Value;
        NextSteps = nextSteps.Value;
    }

    private static long? IdFor(DraftKind kind, DraftPlace place) => place.Kind == kind ? place.ItemId : null;
}
