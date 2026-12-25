namespace Hasana.Domain.Drafts;

/// <summary>What a person writes and where; they have at most one draft in a place.</summary>
/// <param name="ItemId">The id of what the text belongs to: the task, project, goal, Status update, deliverable or Form, as <paramref name="Kind" /> says.</param>
public readonly record struct DraftPlace(DraftKind Kind, long ItemId)
{
    public static DraftPlace OfComment(long taskId) => new(DraftKind.Comment, taskId);

    public static DraftPlace OfStatusUpdate(long projectId) => new(DraftKind.StatusUpdate, projectId);

    public static DraftPlace OfGoalStatusUpdate(long goalId) => new(DraftKind.GoalStatusUpdate, goalId);

    public static DraftPlace OfStatusUpdateComment(long statusUpdateId) => new(DraftKind.StatusUpdateComment, statusUpdateId);

    public static DraftPlace OfVerdict(long deliverableId) => new(DraftKind.Verdict, deliverableId);

    public static DraftPlace OfForm(long formId) => new(DraftKind.Form, formId);
}
