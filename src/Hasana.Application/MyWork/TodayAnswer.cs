namespace Hasana.Application.MyWork;

/// <summary>The answers of one kind the person owes on a task, all of them counted, of which the soonest is due today, overdue or without a date.</summary>
public sealed record TodayAnswer(OwedOnTask OnTask, bool IsLate)
{
    /// <summary><paramref name="answers" /> as seen on <paramref name="today" />.</summary>
    public static TodayAnswer From(OwedOnTask answers, DateOnly today) => new(answers, answers.Owed.DueDate < today);
}
