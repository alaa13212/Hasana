namespace Hasana.Application.MyWork;

/// <summary>What My Tasks reads beside a task for the person with <paramref name="PersonId" />: the project whose page shows it, null when no readable one does, whether it came back to them, and the review or decision they owe on it, if any.</summary>
public sealed record MyTaskReadout(long PersonId, long? ProjectId, bool IsBack, OwedKind? Owed, DateOnly? AnswerDue);
