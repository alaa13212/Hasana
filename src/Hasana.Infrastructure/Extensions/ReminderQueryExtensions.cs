using Hasana.Domain.Calendar;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the reviews and Decision requests with a reminder to send.</summary>
internal static class ReminderQueryExtensions
{
    /// <summary>The ids of the open tasks on which <see cref="Deliverable.TakeReminders" /> or <see cref="DecisionRequest.TakeReminders" /> has a reminder today.</summary>
    public static IQueryable<long> TasksToRemindOf(this HasanaDbContext db, WorkingCalendar calendar)
    {
        DateOnly today = calendar.Today;
        DateOnly latest = ReminderWindow.LatestDate(calendar);
        IQueryable<long> reviewed = db.WaitingReviewRounds()
            .Where(round => round.DueDate <= latest
                            && (round.DueDate < today && round.AuthorLateRemindedFor != round.DueDate
                                || round.Deliverable.TeamId != null && (round.DueDate < today ? round.TeamLateRemindedFor : round.TeamDueSoonRemindedFor) != round.DueDate
                                || round.Deliverable.Reviewers.Any(reviewer => reviewer.IsAwaited && (round.DueDate < today ? reviewer.LateRemindedFor : reviewer.DueSoonRemindedFor) != round.DueDate)))
            .Select(round => round.Deliverable.Review.TaskId);
        IQueryable<long> decided = db.WaitingDecisionRounds()
            .Where(round => round.AnswerBy <= latest
                            && (round.AnswerBy < today && round.AuthorLateRemindedFor != round.AnswerBy
                                || (round.AnswerBy < today ? round.LateRemindedFor : round.DueSoonRemindedFor) != round.AnswerBy))
            .Select(round => round.Request.TaskId);
        return reviewed.Union(decided);
    }
}
