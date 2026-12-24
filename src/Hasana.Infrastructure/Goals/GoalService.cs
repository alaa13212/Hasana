using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Search;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalService(HasanaDbContext db, IGoalAccess access, IGoalActivityLog activity, ICurrentSession session, IWorkingCalendarService calendars, IRichText richText, IMarkdownText markdownText, INoticeProducer notices, TimeProvider clock) : IGoalService
{
    private const int LATEST_ACTIVITY = 10;

    public async Task<IReadOnlyList<GoalSummary>> GetGoalsAsync(GoalsQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        long callerId = session.RequirePersonId();
        if (query.Scope == GoalScope.Team)
            await db.RequireTeamAsync(query.TeamId, cancellationToken);

        IQueryable<Goal> goals = query.Scope switch
        {
            GoalScope.Team => db.Goals.Where(goal => goal.TeamId == query.TeamId),
            GoalScope.Mine => db.Goals.Where(goal => goal.OwnerId == callerId),
            _ => db.Goals.Where(goal => goal.TeamId == null),
        };
        DateOnly today = (await ReadCalendarAsync(cancellationToken)).Today;
        return await goals.AsNoTracking().OrderBy(goal => goal.Period.EndsOn).ThenBy(goal => goal.Name).ThenBy(goal => goal.Id)
            .Select(GoalSummary.ReadOn(today)).ToListAsync(cancellationToken);
    }

    public async Task<GoalChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        new(!session.IsAgent && (await access.ReadRightsAsync(session.RequirePersonId(), cancellationToken)).CanMake(null), await ReadCalendarAsync(cancellationToken));

    public async Task<long> CreateGoalAsync(NewGoalForm form, CancellationToken cancellationToken)
    {
        access.RefuseAgents();
        RefusalRules.Enforce(form);
        long makerId = session.RequirePersonId();
        Goal? made = null;
        await db.ChangeHoldingPersonAsync(makerId, async () =>
        {
            await db.HoldTeamTreeAsync(cancellationToken);
            await RequireActiveAsync(makerId, cancellationToken);
            if (form.TeamId is not null)
                await db.RequireTeamAsync(form.TeamId, cancellationToken);

            if (!(await access.ReadRightsAsync(makerId, cancellationToken)).CanMake(form.TeamId))
                throw new RefusedException(Refusal.GoalCreationNotAllowed);

            await RequireInGoalYearAsync(form.Period!, cancellationToken);
            made = new Goal { Name = form.Name.Trim(), TeamId = form.TeamId, OwnerId = makerId, Period = form.Period!, CreatedAt = clock.GetUtcNow() };
            db.Goals.Add(made);
            activity.Record(new GoalActivity { Goal = made, Kind = GoalActivityKind.Made });
            await db.SaveChangesAsync(cancellationToken);
        });
        return made!.Id;
    }

    public async Task<GoalDetail> GetGoalAsync(long goalId, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        bool canEdit = await access.CanChangeAsync(goal.TeamId, cancellationToken);
        (string description, string descriptionHtml) = await richText.ShowAsync(goal.Description, canEdit, cancellationToken);
        IReadOnlyList<GoalActivityView> latest = await ReadActivityAsync(goalId, LATEST_ACTIVITY + 1, cancellationToken);
        return GoalDetail.From(goal, new GoalReadout(canEdit, description, descriptionHtml, latest.Take(LATEST_ACTIVITY).ToList(), latest.Count > LATEST_ACTIVITY,
            await ReadCalendarAsync(cancellationToken)));
    }

    public async Task<IReadOnlyList<GoalActivityView>> GetActivityAsync(long goalId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(goalId, cancellationToken);
        return await ReadActivityAsync(goalId, null, cancellationToken);
    }

    public async Task<DescriptionDiff> GetDescriptionChangesAsync(long goalId, long revisionId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(goalId, cancellationToken);
        GoalDescriptionRevision revision = await db.GoalDescriptionRevisions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == revisionId && item.Activity.GoalId == goalId, cancellationToken)
                                           ?? throw new RefusedException(Refusal.UnknownDescriptionChange);
        return await DescriptionDiffer.ChangesOfAsync(revision, richText, cancellationToken);
    }

    public async Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken) =>
        await richText.RenderAsync(TextLimit.OF_DESCRIPTION.Store(markdown, markdownText).Value, cancellationToken);

    public async Task RenameAsync(GoalNameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        string name = form.Name.Trim();
        await access.ChangeAsync(form.GoalId, goal =>
        {
            if (goal.Name != name)
                activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.NameChanged, FromName = goal.Name, ToName = name });

            goal.Name = name;
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task DescribeAsync(GoalDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText);
        string seen = StoredText.Of(form.PreviousDescription, markdownText).Value;
        await access.ChangeAsync(form.GoalId, async goal =>
        {
            string previous = goal.Description;
            if (description.Value == previous)
                return;

            if (seen != previous)
                throw new RefusedException(Refusal.DescriptionChanged);

            goal.Describe(description);
            await activity.RecordDescriptionAsync(new GoalDescriptionEdit(goal.Id, previous, description.Value), cancellationToken);
            await notices.ProduceGoalDescriptionMentionsAsync(goal, previous, cancellationToken);
        }, cancellationToken);
    }

    public Task SetOwnerAsync(GoalOwnerForm form, CancellationToken cancellationToken) => form.PersonId is not { } namedId
        ? ChangeOwnerAsync(form, cancellationToken)
        : db.ChangeHoldingPersonAsync(namedId, async () =>
        {
            await db.HoldTeamTreeAsync(cancellationToken);
            await ChangeOwnerAsync(form, cancellationToken);
        });

    public async Task<IReadOnlyList<PersonSummary>> GetOwnerCandidatesAsync(long goalId, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        if (!await access.CanChangeAsync(goal.TeamId, cancellationToken))
            throw new RefusedException(Refusal.GoalChangeNotAllowed);

        IQueryable<Person> eligible = goal.TeamId is { } teamId
            ? db.People.Where(db.WorksOnProjectsOf(teamId, await db.ReadTeamTreeAsync(cancellationToken)))
            : db.People.Where(person => person.IsWorkspaceAdmin || db.TeamMemberships.Any(membership => membership.PersonId == person.Id && membership.Role != TeamRole.Guest));
        return PersonSummary.ByName(await eligible.AsNoTracking().Where(person => person.DeactivatedAt == null).ToListAsync(cancellationToken));
    }

    public async Task SetPeriodAsync(GoalPeriodForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        GoalPeriod period = form.Period!;
        await access.ChangeAsync(form.GoalId, async goal =>
        {
            if (goal.Period == period)
                return;

            await RequireInGoalYearAsync(period, cancellationToken);
            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.PeriodChanged, FromPeriod = goal.Period, ToPeriod = period });
            goal.Period = period;
        }, cancellationToken);
    }

    /// <summary>Names another Goal owner, or none; the caller holds whoever is named and the team tree.</summary>
    private Task ChangeOwnerAsync(GoalOwnerForm form, CancellationToken cancellationToken) =>
        access.ChangeAsync(form.GoalId, async goal =>
        {
            if (goal.OwnerId == form.PersonId)
                return;

            if (form.PersonId is { } personId)
            {
                await RequireEligibleAsync(goal, personId, cancellationToken);
                await notices.ProduceNamedGoalOwnerAsync(goal.Id, personId, cancellationToken);
            }

            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.OwnerChanged, FromOwnerId = goal.OwnerId, ToOwnerId = form.PersonId });
            goal.OwnerId = form.PersonId;
        }, cancellationToken);

    /// <summary>Refuses a person who may not own the goal.</summary>
    private async Task RequireEligibleAsync(Goal goal, long personId, CancellationToken cancellationToken)
    {
        await RequireActiveAsync(personId, cancellationToken);
        if (!(await access.ReadRightsAsync(personId, cancellationToken)).CanOwn(goal.TeamId))
            throw new RefusedException(Refusal.GoalOwnerNotEligible);
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownPerson" /> unless an active person has <paramref name="personId" />.</summary>
    private async Task RequireActiveAsync(long personId, CancellationToken cancellationToken)
    {
        if (!await db.People.AnyAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken))
            throw new RefusedException(Refusal.UnknownPerson);
    }

    private async Task RequireInGoalYearAsync(GoalPeriod period, CancellationToken cancellationToken)
    {
        if (!period.FitsYearsFrom(await db.ReadGoalYearStartMonthAsync(cancellationToken)))
            throw new RefusedException(Refusal.InvalidGoalPeriod);
    }

    private async Task<GoalCalendar> ReadCalendarAsync(CancellationToken cancellationToken) =>
        new((await calendars.ReadCalendarAsync(clock, cancellationToken)).Today, await db.ReadGoalYearStartMonthAsync(cancellationToken));

    private async Task<IReadOnlyList<GoalActivityView>> ReadActivityAsync(long goalId, int? count, CancellationToken cancellationToken)
    {
        IQueryable<GoalActivity> newestFirst = db.GoalActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.FromOwner).Include(entry => entry.ToOwner)
            .Where(entry => entry.GoalId == goalId)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id);
        List<GoalActivity> entries = await (count is { } take ? newestFirst.Take(take) : newestFirst).ToListAsync(cancellationToken);
        long[] ids = entries.Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = await db.GoalDescriptionRevisions.Where(revision => ids.Contains(revision.ActivityId))
            .ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        return entries.Select(entry => GoalActivityView.From(entry, revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null)).ToList();
    }
}
