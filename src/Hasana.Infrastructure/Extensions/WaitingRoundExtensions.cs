using System.Linq.Expressions;
using Hasana.Domain.Attachments;
using Hasana.Domain.Reviews;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds the Review, Decision and Wizard rounds on open tasks that wait for an answer, and whose.</summary>
internal static class WaitingRoundExtensions
{
    /// <summary>The latest rounds of the deliverables a verdict is waited for on.</summary>
    public static IQueryable<ReviewRound> WaitingReviewRounds(this HasanaDbContext db) =>
        db.ReviewRounds.Where(round => round.Deliverable.IsAwaited && round.Deliverable.Review.Task.ClosedAt == null
                                                                   && !round.Deliverable.Rounds.Any(later => later.Number > round.Number));

    /// <summary>The latest rounds of the deliverables that are stalled while their Author is deactivated, which their <see cref="Deliverable.StallToldIds" /> were told of.</summary>
    public static IQueryable<ReviewRound> StalledReviewRounds(this HasanaDbContext db) =>
        db.ReviewRounds.Where(round => round.EndedAt == null && round.Deliverable.StallToldIds.Length > 0 && round.Author.DeactivatedAt != null && round.Deliverable.Review.Task.ClosedAt == null
                                       && !round.Deliverable.Rounds.Any(later => later.Number > round.Number));

    /// <summary>The waiting rounds of the Decision requests that are stalled while their Author is deactivated, which their <see cref="DecisionRequest.StallToldIds" /> were told of.</summary>
    public static IQueryable<DecisionRound> StalledDecisionRounds(this HasanaDbContext db) =>
        db.WaitingDecisionRounds().Where(round => round.Request.StallToldIds.Length > 0 && round.Author.DeactivatedAt != null);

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
}
