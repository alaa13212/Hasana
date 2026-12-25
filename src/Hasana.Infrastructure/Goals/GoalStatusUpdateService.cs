using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Drafts;
using Hasana.Domain.Goals;
using Hasana.Domain.Search;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Drafts;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Likes;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalStatusUpdateService(HasanaDbContext db, IGoalAccess access, IGoalStandings standings, IGoalActivityLog activity, IVisibility visibility, IRichText richText, IMarkdownText markdownText, INoticeProducer notices, IGivenLikes likes, IDraftClearing drafts, ICurrentSession session, TimeProvider clock) : IGoalStatusUpdateService
{
    public async Task<GoalStatusUpdateList> GetStatusUpdatesAsync(long goalId, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        bool canReport = await access.CanReportAsync(goal, cancellationToken);
        IQueryable<GoalStatusUpdate> newestFirst = db.GoalStatusUpdates.AsNoTracking().Where(update => update.GoalId == goalId).NewestFirst();
        GoalStatusUpdate? latest = await newestFirst.Include(update => update.Goal).Include(update => update.Author).FirstOrDefaultAsync(cancellationToken);
        List<GoalStatusUpdateSummary> earlier = latest is null
            ? []
            : await newestFirst.Where(update => update.Id != latest.Id && update.PostedAt <= latest.PostedAt).Select(GoalStatusUpdateSummary.FROM_STATUS_UPDATE).ToListAsync(cancellationToken);
        return new GoalStatusUpdateList(canReport && !goal.IsClosed, latest is null ? null : await ViewAsync(latest, canReport, cancellationToken), earlier);
    }

    public async Task<GoalStatusUpdateView> GetStatusUpdateAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        GoalStatusUpdate update = await FindAsync(statusUpdateId, cancellationToken);
        return await ViewAsync(update, await access.CanReportAsync(update.Goal, cancellationToken), cancellationToken);
    }

    public async Task<long> PostAsync(NewGoalStatusUpdateForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        WrittenStatusUpdate<GoalStatus> written = WrittenStatusUpdate<GoalStatus>.Of(form, markdownText, cancellationToken);
        RequireOpen(written.Value);
        IReadOnlyList<MentionLink> mentioned = written.Mentions(cancellationToken);
        GoalStatusUpdate posted = null!;
        await access.ChangeStatusUpdatesAsync(form.GoalId, async goal =>
        {
            access.RequireOpen(goal);
            GoalStanding? progress = form.Number is { } number
                ? standings.SetValue(goal, new GoalValueForm { GoalId = goal.Id, Line = form.Line, Number = number })
                : await standings.ReadAsync(goal, cancellationToken);
            posted = Add(goal, progress);
            written.WriteTo(posted);
            Record(posted, GoalActivityKind.StatusUpdatePosted);
            await notices.ProduceGoalStatusUpdateMentionsAsync(new GoalStatusUpdateMentions(goal.Id, mentioned, ToldId: null), cancellationToken);
            await drafts.ClearAsync(DraftPlace.OfGoalStatusUpdate(form.GoalId), cancellationToken);
        }, cancellationToken);
        return posted.Id;
    }

    public async Task EditAsync(GoalStatusUpdateEditForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long goalId = (await FindAsync(form.StatusUpdateId, cancellationToken)).GoalId;
        WrittenStatusUpdate<GoalStatus> written = WrittenStatusUpdate<GoalStatus>.Of(form, markdownText, cancellationToken);
        WrittenStatusUpdate<GoalStatus> seen = WrittenStatusUpdate<GoalStatus>.Seen(form.Previous, markdownText, cancellationToken);
        IReadOnlyList<MentionLink> mentioned = written.Mentions(cancellationToken).Except(seen.Mentions(cancellationToken)).ToList();
        await access.ChangeStatusUpdatesAsync(goalId, async goal =>
        {
            GoalStatusUpdate update = await TakeAsync(goal, form.StatusUpdateId, cancellationToken);
            if (written.IsIn(update))
                return;

            if (!seen.IsIn(update))
                throw new RefusedException(Refusal.StatusUpdateChanged);

            if (GoalStatusUpdate.IsOpen(update.Value))
                RequireOpen(written.Value);

            written.WriteTo(update);
            update.IsEdited = true;
            bool isReopening = goal.ClosingUpdateId == update.Id && GoalStatusUpdate.IsOpen(written.Value);
            if (isReopening)
                await ReopenAsync(goal, cancellationToken);

            await notices.ProduceGoalStatusUpdateMentionsAsync(new GoalStatusUpdateMentions(goal.Id, mentioned, isReopening ? goal.OwnerId : null), cancellationToken);
        }, cancellationToken);
    }

    public async Task DeleteAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        long goalId = (await FindAsync(statusUpdateId, cancellationToken)).GoalId;
        await access.ChangeStatusUpdatesAsync(goalId, async goal =>
        {
            GoalStatusUpdate update = await TakeAsync(goal, statusUpdateId, cancellationToken);
            Record(update, GoalActivityKind.StatusUpdateDeleted);
            if (goal.ClosingUpdateId == update.Id)
                await ReopenAsync(goal, cancellationToken);

            goal.LeavePassedReminders(clock.GetUtcNow());
            db.GoalStatusUpdates.Remove(update);
        }, cancellationToken);
    }

    public Task CloseAsync(GoalClosingForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        GoalStatus result = form.Result!.Value;
        if (GoalStatusUpdate.IsOpen(result))
            throw new RefusedException(Refusal.GoalStatusNotClosing);

        return access.ChangeOpenAsync(form.GoalId, async goal =>
        {
            GoalStatusUpdate closing = Add(goal, await standings.ReadAsync(goal, cancellationToken));
            closing.Value = result;
            goal.Close(closing);
            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.Closed, Status = result });
            await notices.ProduceGoalClosedAsync(goal, result, cancellationToken);
        }, cancellationToken);
    }

    public Task ReopenAsync(long goalId, CancellationToken cancellationToken) =>
        access.ChangeAsync(goalId, goal => goal.IsClosed ? ReopenAsync(goal, cancellationToken) : Task.CompletedTask, cancellationToken);

    /// <summary>Refuses a status that only closing a goal gives.</summary>
    private static void RequireOpen(GoalStatus status)
    {
        if (!GoalStatusUpdate.IsOpen(status))
            throw new RefusedException(Refusal.GoalStatusNotOpen);
    }

    /// <summary>Opens a closed goal, which the caller holds, and tells its owner.</summary>
    private Task ReopenAsync(Goal goal, CancellationToken cancellationToken)
    {
        goal.Reopen(clock.GetUtcNow());
        activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.Reopened });
        return notices.ProduceGoalReopenedAsync(goal, cancellationToken);
    }

    /// <summary>A new update of <paramref name="goal" /> by the caller, which stood at <paramref name="progress" />.</summary>
    private GoalStatusUpdate Add(Goal goal, GoalStanding? progress)
    {
        GoalStatusUpdate update = new() { GoalId = goal.Id, AuthorId = session.RequirePersonId(), PostedAt = clock.GetUtcNow(), Progress = progress };
        db.GoalStatusUpdates.Add(update);
        return update;
    }

    private void Record(GoalStatusUpdate update, GoalActivityKind kind) =>
        activity.Record(new GoalActivity { GoalId = update.GoalId, Kind = kind, Status = update.Value, StatusUpdateTitle = update.Title });

    /// <summary>The update with <paramref name="statusUpdateId" />, with its goal and author, untracked; refuses with <see cref="Refusal.UnknownStatusUpdate" /> unless the caller may read the goal.</summary>
    private async Task<GoalStatusUpdate> FindAsync(long statusUpdateId, CancellationToken cancellationToken)
    {
        _ = session.RequirePersonId();
        return await db.GoalStatusUpdates.AsNoTracking().Include(update => update.Goal).Include(update => update.Author)
            .WherePart(update => update.Goal, (await visibility.GetScopeAsync(cancellationToken)).Goals).FindStatusUpdateAsync(statusUpdateId, cancellationToken);
    }

    /// <summary>The update of <paramref name="goal" /> with <paramref name="statusUpdateId" />, tracked; refuses with <see cref="Refusal.UnknownStatusUpdate" /> once it is gone.</summary>
    private Task<GoalStatusUpdate> TakeAsync(Goal goal, long statusUpdateId, CancellationToken cancellationToken) =>
        db.GoalStatusUpdates.Where(update => update.GoalId == goal.Id).FindStatusUpdateAsync(statusUpdateId, cancellationToken);

    private async Task<GoalStatusUpdateView> ViewAsync(GoalStatusUpdate update, bool canEdit, CancellationToken cancellationToken) =>
        GoalStatusUpdateView.From(update, await richText.ReadOutAsync(update, new StatusUpdateReading(canEdit, await likes.ReadOfGoalStatusUpdateAsync(update.Id, cancellationToken)), cancellationToken));
}
