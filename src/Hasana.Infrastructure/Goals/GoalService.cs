using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Goals;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.AccessRequests;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.Search;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.AccessRequests;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Goals;

internal sealed class GoalService(HasanaDbContext db, IWorkChanges changes, IGoalAccess access, IVisibility visibility, IGoalListReader lists, IGoalActivityLog activity, IGoalActivityReader activityReader, ICurrentSession session, IWorkingCalendarService calendars, IRichText richText, ISelfSavedTexts texts, IReplacedDescriptions replacements, ITextPictures pictures, IMarkdownText markdownText, INoticeProducer notices, IDescriptionMentions mentions, IItemMembers members, IAccessRequestSettling accessRequests, IGoalConnectionService connections, TimeProvider clock) : IGoalService
{
    private const int LATEST_ACTIVITY = 10;

    public async Task<GoalList> GetGoalsAsync(GoalsQuery query, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(query);
        _ = session.RequirePersonId();
        if (query.Scope == GoalScope.Team)
            await db.RequireTeamAsync(query.TeamId, cancellationToken);

        return await lists.ReadAsync(query, (await ReadCalendarAsync(cancellationToken)).Today, cancellationToken);
    }

    public async Task<GoalChoices> GetChoicesAsync(CancellationToken cancellationToken) =>
        new(!session.IsAgent && (await access.ReadRightsAsync(session.RequirePersonId(), cancellationToken)).CanMake(null), await ReadCalendarAsync(cancellationToken));

    public async Task<long> CreateGoalAsync(NewGoalForm form, CancellationToken cancellationToken)
    {
        access.RefuseAgents();
        RefusalRules.Enforce(form);
        long makerId = session.RequirePersonId();
        List<long> memberIds = form.MemberIds.Distinct().ToList();
        Goal? made = null;
        await db.ChangeTogetherAsync(async () =>
        {
            if (form.TeamId is { } teamId)
                await db.RequireTeamInUseAsync(teamId, cancellationToken);

            long? parentOwnerId = form is { Visibility: ItemVisibility.Private, ParentId: { } privateParentId } ? await FindPrivateOwnerAsync(privateParentId, cancellationToken) : null;
            await db.HoldPeopleSharedAsync([makerId, .. memberIds, .. parentOwnerId is { } heldId ? new[] { heldId } : []], cancellationToken);
            await db.HoldTeamTreeAsync(cancellationToken);
            await RequireActiveAsync(makerId, cancellationToken);
            if (!(await access.ReadRightsAsync(makerId, cancellationToken)).CanMake(form.TeamId))
                throw new RefusedException(Refusal.GoalCreationNotAllowed);

            await RequireInGoalYearAsync(form.Period!, cancellationToken);
            if (form.ParentId is not null)
                memberIds = memberIds.Except(await db.ReadDeactivatedAsync(memberIds, cancellationToken)).ToList();

            await db.RequireActivePeopleAsync(memberIds, cancellationToken);
            made = new Goal { Name = form.Name.Trim(), TeamId = form.TeamId, Visibility = form.Visibility, OwnerId = makerId, Period = form.Period!, CreatedAt = clock.GetUtcNow() };
            made.StartReminders(made.CreatedAt);
            made.Members.AddRange(memberIds.Select(personId => new GoalMember { PersonId = personId }));
            db.Goals.Add(made);
            activity.Record(new GoalActivity { Goal = made, Kind = GoalActivityKind.Made });
            await changes.SaveSoFarAsync(cancellationToken);
            if (memberIds.Count > 0)
                await notices.ProduceAddedToGoalAsync(made.Id, memberIds, cancellationToken);

            if (form.ParentId is { } parentId)
                await connections.ConnectAsync(new GoalItemForm { GoalId = parentId, Kind = GoalItemKind.Goal, ItemId = made.Id }, cancellationToken);

            await changes.SaveSoFarAsync(cancellationToken);
            if (form is { ParentId: not null, Visibility: ItemVisibility.Private })
                await AddParentOwnerAsync(made, form.ParentId.Value, cancellationToken);

            await changes.SaveSoFarAsync(cancellationToken);
        });
        return made!.Id;
    }

    public async Task<GoalDetail> GetGoalAsync(long goalId, CancellationToken cancellationToken)
    {
        Goal goal = await access.RequireReadAsync(goalId, cancellationToken);
        goal.Members = await db.GoalMembers.AsNoTracking().Include(member => member.Person).Where(member => member.GoalId == goalId).ToListAsync(cancellationToken);
        bool canEdit = await access.CanChangeAsync(goal.TeamId, cancellationToken);
        (string description, string descriptionHtml) = await richText.ShowAsync(goal.Description, canEdit, cancellationToken);
        ActivityPage<GoalActivityView> latest = await activityReader.ReadAsync(new ActivityQuery { ItemId = goalId }, LATEST_ACTIVITY, cancellationToken);
        GoalCalendar calendar = await ReadCalendarAsync(cancellationToken);
        GoalStatus? status = await db.Goals.Where(item => item.Id == goalId).Select(GoalSummary.ReadOn(calendar.Today)).Select(summary => summary.Status).SingleOrDefaultAsync(cancellationToken);
        return GoalDetail.From(goal, new GoalReadout(canEdit, await access.CanDeleteAsync(goal.TeamId, cancellationToken), description, descriptionHtml, latest.Items, latest.HasMore,
            calendar, status)
        { CanAddSubgoals = canEdit && !goal.IsClosed && (await access.ReadRightsAsync(session.RequirePersonId(), cancellationToken)).CanMake(goal.TeamId) });
    }

    public async Task<ActivityPage<GoalActivityView>> GetActivityAsync(ActivityQuery query, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(query.ItemId, cancellationToken);
        return await activityReader.ReadAsync(query, ActivityQuery.PAGE_SIZE, cancellationToken);
    }

    public async Task<DescriptionDiff> GetDescriptionChangesAsync(long goalId, long revisionId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(goalId, cancellationToken);
        GoalDescriptionRevision revision = await db.GoalDescriptionRevisions.AsNoTracking().FirstOrDefaultAsync(item => item.Id == revisionId && item.Activity.GoalId == goalId, cancellationToken)
                                           ?? throw new RefusedException(Refusal.UnknownDescriptionChange);
        return await DescriptionDiffer.ChangesOfAsync(revision, richText, cancellationToken);
    }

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

    public async Task<SavedDescription> DescribeAsync(GoalDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireChangeAsync(form.GoalId, cancellationToken);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText, cancellationToken);
        StandingText? standing = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await access.ChangeAsync(form.GoalId, async goal =>
            {
                string previous = goal.Description;
                StoredText owned = TextLimit.OF_DESCRIPTION.RequireFitting(await pictures.OwnAsync(TextOwner.Goal(goal.Id), description, cancellationToken));
                standing = await texts.DescribeAsync(goal, WrittenText.From(form, owned), cancellationToken);
                if (standing.DidChange)
                {
                    GoalDescriptionRevision? revision = await activity.RecordDescriptionAsync(new GoalDescriptionEdit(goal.Id, previous, owned.Value, goal.DescriptionVersion), cancellationToken);
                    await replacements.TellAsync(new DescriptionReplacement(goal, previous, WrittenText.From(form, owned), revision), cancellationToken);
                    await mentions.HoldAsync(new DescriptionWriting(Described(goal.Id), previous, owned.Value), cancellationToken);
                    await pictures.FollowAsync(TextOwner.Goal(goal.Id), cancellationToken);
                }
            }, cancellationToken);
            if (form.IsLeaving)
                await LeaveDescriptionAsync(form.GoalId, cancellationToken);
        }, cancellationToken);
        return (await richText.ShowAsync(standing!.Text, canEdit: true, cancellationToken)).AsSaved(standing);
    }

    public Task LeaveDescriptionAsync(long goalId, CancellationToken cancellationToken) => mentions.SettleAsync(Described(goalId), cancellationToken);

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
            goal.MoveTo(period, clock.GetUtcNow());
        }, cancellationToken);
    }

    public async Task SetCadenceAsync(GoalCadenceForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeAsync(form.GoalId, goal =>
        {
            if (goal.StatusCadence == form.Cadence)
                return Task.CompletedTask;

            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.StatusCadenceChanged, FromCadence = goal.StatusCadence, ToCadence = form.Cadence });
            goal.ReportEvery(form.Cadence, clock.GetUtcNow());
            return Task.CompletedTask;
        }, cancellationToken);
    }

    public async Task SetVisibilityAsync(GoalVisibilityForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeAsync(form.GoalId, async goal =>
        {
            if (goal.Visibility == form.Visibility)
                return;

            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.VisibilityChanged, FromVisibility = goal.Visibility, ToVisibility = form.Visibility });
            goal.Visibility = form.Visibility;
            if (form.Visibility == ItemVisibility.Public)
                await accessRequests.SettleItemAsync(AccessItem.OfGoal(goal.Id), cancellationToken);
        }, cancellationToken);
    }

    public async Task AddMemberAsync(GoalMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await db.ChangeHoldingPersonAsync(personId, () => access.ChangeAsync(form.GoalId, async goal =>
        {
            await RequireActiveAsync(personId, cancellationToken);
            if (await members.AddToGoalAsync(goal.Id, personId, cancellationToken))
                await notices.ProduceAddedToGoalAsync(goal.Id, [personId], cancellationToken);
        }, cancellationToken));
    }

    public async Task RemoveMemberAsync(GoalMemberForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.ChangeAsync(form.GoalId, async goal =>
            db.GoalMembers.RemoveRange(await db.GoalMembers.Where(member => member.GoalId == goal.Id && member.PersonId == form.PersonId).ToListAsync(cancellationToken)), cancellationToken);
    }

    public Task DeleteAsync(long goalId, CancellationToken cancellationToken) =>
        access.ChangeAsReaderAsync(goalId, async goal =>
        {
            if (!await access.CanDeleteAsync(goal.TeamId, cancellationToken))
                throw new RefusedException(Refusal.GoalDeleteNotAllowed);

            await accessRequests.SettleItemAsync(AccessItem.OfGoal(goal.Id), cancellationToken);
            goal.Delete(session.RequirePersonId(), clock.GetUtcNow());
            activity.Record(new GoalActivity { GoalId = goal.Id, Kind = GoalActivityKind.Deleted });
            await notices.ProduceGoalDeletedAsync(goal, cancellationToken);
        }, cancellationToken);

    /// <summary>The id of the owner of the goal with <paramref name="goalId" /> when it is Private and has one; null otherwise.</summary>
    private Task<long?> FindPrivateOwnerAsync(long goalId, CancellationToken cancellationToken) =>
        db.Goals.Where(goal => goal.Id == goalId && goal.Visibility == ItemVisibility.Private).Select(goal => goal.OwnerId).SingleOrDefaultAsync(cancellationToken);

    /// <summary>Makes the owner of the Private goal with <paramref name="parentId" />, which is held, a Goal member of the saved <paramref name="subgoal" /> and tells them, unless they may read it already.</summary>
    private async Task AddParentOwnerAsync(Goal subgoal, long parentId, CancellationToken cancellationToken)
    {
        if (await FindPrivateOwnerAsync(parentId, cancellationToken) is not { } ownerId)
            return;

        ReadScope scope = await visibility.GetScopeOfAsync(ownerId, cancellationToken);
        if (await db.Goals.Where(scope.Goals).AnyAsync(goal => goal.Id == subgoal.Id, cancellationToken))
            return;

        db.GoalMembers.Add(new GoalMember { GoalId = subgoal.Id, PersonId = ownerId });
        await notices.ProduceAddedToGoalAsync(subgoal.Id, [ownerId], cancellationToken);
    }

    private static DescribedItem Described(long goalId) => new(DescribedKind.Goal, goalId);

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
                await accessRequests.SettleMemberAsync(personId, AccessItem.OfGoal(goal.Id), cancellationToken);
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
    private Task RequireActiveAsync(long personId, CancellationToken cancellationToken) => db.RequireActivePeopleAsync([personId], cancellationToken);

    private async Task RequireInGoalYearAsync(GoalPeriod period, CancellationToken cancellationToken)
    {
        if (!period.FitsYearsFrom(await db.ReadGoalYearStartMonthAsync(cancellationToken)))
            throw new RefusedException(Refusal.InvalidGoalPeriod);
    }

    private async Task<GoalCalendar> ReadCalendarAsync(CancellationToken cancellationToken) =>
        new((await calendars.ReadCalendarAsync(clock, cancellationToken)).Today, await db.ReadGoalYearStartMonthAsync(cancellationToken));
}
