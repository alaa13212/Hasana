using System.Linq.Expressions;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.MyWork;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the Review, Decision and Wizard rounds on open tasks that wait for an answer, and whose, and the stalled ones that wait for a lead to ask somebody else.</summary>
internal static class WaitingRoundExtensions
{
    /// <summary>The latest rounds of the deliverables a verdict is waited for on.</summary>
    public static IQueryable<ReviewRound> WaitingReviewRounds(this HasanaDbContext db) =>
        db.LatestReviewRounds().Where(round => round.Deliverable.IsAwaited);

    /// <summary>The stalled deliverables and Decision requests whose Author is deactivated, once for each person told of the stall.</summary>
    public static IQueryable<StalledAsk> StalledAsks(this HasanaDbContext db) =>
        db.LatestReviewRounds().Where(round => round.EndedAt == null && round.Author.DeactivatedAt != null)
            .SelectMany(round => round.Deliverable.StallToldIds, (round, toldId) => new StalledAsk
            {
                TaskId = round.Deliverable.Review.TaskId,
                TeamId = round.Deliverable.Review.Task.AssigneeTeamId ?? round.Deliverable.Review.Task.Project.TeamId,
                ItemId = round.DeliverableId,
                AuthorId = round.AuthorId,
                AskedAt = round.SubmittedAt,
                ToldId = toldId,
                CanAsk = !round.Deliverable.Review.Deliverables.Any(deliverable => deliverable.Reviewers.Any(reviewer =>
                    reviewer.PersonId == toldId && !(reviewer.PersonId == round.Deliverable.Review.Task.AssigneeId && db.ExpectedDeliverables.Any(item => item.DeliverableId == deliverable.Id)) && (round.Deliverable.Review.ReturnedAt == null || deliverable.IsAwaited || deliverable.Id == round.DeliverableId || reviewer.IsRequired))),
            })
            .Concat(db.WaitingDecisionRounds().Where(round => round.Author.DeactivatedAt != null)
                .SelectMany(round => round.Request.StallToldIds, (round, toldId) => new StalledAsk
                {
                    TaskId = round.Request.TaskId,
                    TeamId = round.Request.Task.AssigneeTeamId ?? round.Request.Task.Project.TeamId,
                    ItemId = round.RequestId,
                    AuthorId = round.AuthorId,
                    AskedAt = round.AskedAt,
                    ToldId = toldId,
                    CanAsk = true,
                }));

    /// <summary>The rounds a decision is waited for on.</summary>
    public static IQueryable<DecisionRound> WaitingDecisionRounds(this HasanaDbContext db) =>
        db.DecisionRounds.Where(round => round.EndedAt == null && round.Outcome == null && round.Request.Task.ClosedAt == null);

    /// <summary>
    ///     The people waited for to finish an open Wizard round, by the round. Someone who may no longer read its task is among them, for the caller to leave out.
    /// </summary>
    public static IQueryable<WizardAsk> WaitingWizardAsks(this HasanaDbContext db) => db.UnfinishedWizardAsks().InOpenRounds();

    /// <summary>The active people asked to answer a Wizard round, open or closed, who have no finished answers to it.</summary>
    public static IQueryable<WizardAsk> UnfinishedWizardAsks(this HasanaDbContext db) =>
        db.WizardAsks.Where(ask => ask.Person.DeactivatedAt == null
                                   && !db.WizardAnswersFiles.Any(file => file.RoundId == ask.RoundId && file.Attachment.AddedById == ask.PersonId && file.Attachment.DeletedAt == null));

    /// <summary>The files, not taken off, of those who finished a round among <paramref name="roundIds" />, each with its attachment.</summary>
    public static IQueryable<WizardAnswersFile> FinishedWizardFiles(this HasanaDbContext db, long[] roundIds) => db.WizardAnswersFiles.AsNoTracking().Include(file => file.Attachment)
        .Where(file => file.RoundId != null && roundIds.Contains(file.RoundId.Value) && file.Attachment.DeletedAt == null);

    /// <summary>Those of <paramref name="asks" /> to answer a round that is open: nobody closed it, its file is on its task and may be opened, and the task is open.</summary>
    public static IQueryable<WizardAsk> InOpenRounds(this IQueryable<WizardAsk> asks) =>
        asks.InStandingRounds().Where(ask => ask.Task.ClosedAt == null);

    /// <summary>Those of <paramref name="asks" /> to answer a round that is open but for its task, which may be closed.</summary>
    public static IQueryable<WizardAsk> InStandingRounds(this IQueryable<WizardAsk> asks) =>
        asks.Where(ask => ask.Round.ClosedAt == null && ask.Round.Attachment.DeletedAt == null && ask.Round.Attachment.Scan == ScanState.Ready);

    /// <summary>Whether a waiting round waits for the verdict of the person with <paramref name="personId" />.</summary>
    public static Expression<Func<ReviewRound, bool>> VerdictWantedFrom(long personId) =>
        round => round.Deliverable.Reviewers.Any(reviewer => reviewer.PersonId == personId && reviewer.IsAwaited);

    /// <summary>Whether a waiting round waits for the decision of the person with <paramref name="personId" />.</summary>
    public static Expression<Func<DecisionRound, bool>> DecisionWantedFrom(long personId) => round => round.DeciderId == personId;

    /// <summary>The latest round of each deliverable on an open task.</summary>
    private static IQueryable<ReviewRound> LatestReviewRounds(this HasanaDbContext db) =>
        db.ReviewRounds.Where(round => round.Deliverable.Review.Task.ClosedAt == null && !round.Deliverable.Rounds.Any(later => later.Number > round.Number));
}
