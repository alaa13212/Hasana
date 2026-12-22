namespace Hasana.Application.MyWork;

/// <summary>The reviews or the decisions the person owes on a task, all of them counted, of which the soonest is due today or overdue.</summary>
public sealed record TodayAnswer(long TaskId, string Name, OwedOfKind Owed, bool IsLate)
{
    /// <summary><paramref name="answers" /> as seen on <paramref name="today" />.</summary>
    public static TodayAnswer From(OwedOnTask answers, DateOnly today) => new(answers.TaskId, answers.Name, answers.Owed, answers.Owed.DueDate < today);
}
