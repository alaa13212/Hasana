using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Teams;

internal sealed class TeamService(HasanaDbContext db, ILiveReach reach, ITeamPolicyLog policies, ICurrentSession session, TimeProvider clock) : ITeamService
{
    private long CallerId => session.RequirePersonId();

    public async Task<TeamList> GetTeamsAsync(CancellationToken cancellationToken)
    {
        WorkspaceStanding standing = await db.ReadStandingAsync(CallerId, cancellationToken);
        List<Team> teams = await db.Teams.AsNoTracking().OrderBy(team => team.Name).ThenBy(team => team.Id).ToListAsync(cancellationToken);
        ILookup<long, TeamMembership> memberships = (await db.TeamMemberships.AsNoTracking().OfActivePeople().Include(membership => membership.Person).ToListAsync(cancellationToken))
            .ToLookup(membership => membership.TeamId);
        TeamTree tree = new(teams.Select(team => team.ToNode()));
        return new TeamList(
            standing.IsWorkspaceAdmin,
            teams.Select(team => TeamSummary.From(team, new TeamReadout(tree.RightsIn(team.Id, standing), memberships[team.Id].ToList()))).ToList(),
            await db.ReadTeamSourceAsync(cancellationToken));
    }

    public async Task<IReadOnlyList<TeamMember>> GetMembersAsync(long teamId, CancellationToken cancellationToken)
    {
        if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTeam);

        List<TeamMember> members = await db.TeamMemberships.OfActivePeople()
            .Where(membership => membership.TeamId == teamId)
            .Select(membership => new TeamMember(membership.PersonId, membership.Person.Name, membership.Role))
            .ToListAsync(cancellationToken);
        return TeamRoster.From(teamId, members).Members;
    }

    public async Task<IReadOnlyList<TeamRoster>> GetRostersAsync(CancellationToken cancellationToken)
    {
        _ = CallerId;
        List<TeamMembership> memberships = await db.TeamMemberships.AsNoTracking().OfActivePeople().Include(membership => membership.Person).ToListAsync(cancellationToken);
        return memberships.GroupBy(membership => membership.TeamId, membership => TeamMember.From(PersonSummary.From(membership.Person), membership.Role))
            .Select(team => TeamRoster.From(team.Key, team)).ToList();
    }

    public async Task<IReadOnlyList<PersonSummary>> GetPeopleAsync(CancellationToken cancellationToken)
    {
        List<Person> people = await db.People.AsNoTracking()
            .Where(person => person.DeactivatedAt == null)
            .OrderBy(person => person.Name)
            .ThenBy(person => person.Id)
            .ToListAsync(cancellationToken);
        return people.Select(PersonSummary.From).ToList();
    }

    public async Task<long> CreateTeamAsync(NewTeamForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await RefuseUnlessCreatorAsync(form.ParentId, cancellationToken);
        Team? made = null;
        await (form.ParentId is { } parentId ? db.ChangeHoldingTeamAsync(parentId, CreateAsync) : db.ChangeTogetherAsync(CreateAsync));
        return made!.Id;

        async Task CreateAsync()
        {
            await db.HoldPersonSharedAsync(CallerId, cancellationToken);
            await RefuseUnlessCreatorAsync(form.ParentId, cancellationToken);
            made = new Team { Name = form.Name.Trim(), ParentId = form.ParentId, CreatedAt = clock.GetUtcNow() };
            db.Teams.Add(made);
            db.DeliverableKinds.AddRange(DeliverableKind.BuiltInFor(made));
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    public async Task RenameTeamAsync(TeamNameForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await RefuseUnlessManagerAsync(form.TeamId, Refusal.TeamRenameNotAllowed, cancellationToken);
        await db.ChangeHoldingTeamAsync(form.TeamId, async () =>
        {
            await db.HoldPersonSharedAsync(CallerId, cancellationToken);
            await RefuseUnlessManagerAsync(form.TeamId, Refusal.TeamRenameNotAllowed, cancellationToken);
            Team team = await db.Teams.SingleAsync(candidate => candidate.Id == form.TeamId, cancellationToken);
            team.Name = form.Name.Trim();
            await db.SaveChangesAsync(cancellationToken);
            await reach.RecordTeamAsync(db, form.TeamId, cancellationToken);
        });
    }

    public async Task MoveTeamAsync(MoveTeamForm form, CancellationToken cancellationToken)
    {
        await RefuseUnlessMovableAsync(form, cancellationToken);
        await db.ChangeHoldingAsync($"SELECT 1 FROM people WHERE id = {CallerId} FOR SHARE; LOCK TABLE teams IN EXCLUSIVE MODE", async () =>
        {
            await RefuseUnlessMovableAsync(form, cancellationToken);
            Team moved = await db.Teams.SingleAsync(team => team.Id == form.TeamId, cancellationToken);
            moved.ParentId = form.ParentId;
            await db.SaveChangesAsync(cancellationToken);
            await reach.RecordTeamAsync(db, form.TeamId, cancellationToken);
        });
    }

    public async Task SetMemberAsync(MembershipForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        long personId = form.PersonId!.Value;
        await ChangeMembersAsync(new MemberChange(form.TeamId, personId, async memberships =>
        {
            DispatcherSnapshot previousDispatchers = DispatchersAmong(memberships);
            TeamMembership? existing = memberships.FirstOrDefault(membership => membership.PersonId == personId);
            if (existing is null)
            {
                Person person = await db.People.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == personId && candidate.DeactivatedAt == null, cancellationToken)
                                ?? throw new RefusedException(Refusal.UnknownPerson);
                AddMembership(new NewMembership(form.TeamId, person, form.Role, memberships));
            }
            else
                existing.Role = form.Role;

            await RecordDispatcherChangeIfChangedAsync(new DispatcherChange(form.TeamId, previousDispatchers, memberships), cancellationToken);
            return true;
        }), cancellationToken);
    }

    public Task RemoveMemberAsync(long teamId, long personId, CancellationToken cancellationToken) =>
        ChangeMembersAsync(new MemberChange(teamId, personId, async memberships =>
        {
            TeamMembership? existing = memberships.FirstOrDefault(membership => membership.PersonId == personId);
            if (existing is null)
                return false;

            DispatcherSnapshot previousDispatchers = DispatchersAmong(memberships);
            db.TeamMemberships.Remove(existing);
            memberships.Remove(existing);
            await RecordDispatcherChangeIfChangedAsync(new DispatcherChange(teamId, previousDispatchers, memberships), cancellationToken);
            return true;
        }), cancellationToken);

    public async Task<int> CountTasksLeftByAsync(long teamId, long personId, CancellationToken cancellationToken)
    {
        await RefuseUnlessManagerAsync(teamId, Refusal.MembershipChangeNotAllowed, cancellationToken);
        IQueryable<TaskItem> alreadyLeft = db.TasksToReassign;
        return await db.Tasks.CountAsync(task => task.ClosedAt == null && task.AssigneeId == personId && task.AssigneeTeamId == teamId && !alreadyLeft.Any(left => left.Id == task.Id), cancellationToken);
    }

    public async Task<TeamPolicies> GetPoliciesAsync(long teamId, CancellationToken cancellationToken)
    {
        _ = CallerId;
        Team? team = await db.Teams.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == teamId, cancellationToken);
        if (team is null)
            throw new RefusedException(Refusal.UnknownTeam);

        List<TeamMember> dispatchers = await db.TeamMemberships.AsNoTracking().OfActivePeople()
            .Where(membership => membership.TeamId == teamId && membership.Role == TeamRole.Dispatcher)
            .Select(membership => new TeamMember(membership.PersonId, membership.Person.Name, membership.Role))
            .ToListAsync(cancellationToken);
        List<TeamPolicyChange> changes = await db.TeamPolicyChanges.AsNoTracking()
            .Where(change => change.TeamId == teamId)
            .OrderByDescending(change => change.ChangedAt)
            .ThenByDescending(change => change.Id)
            .ToListAsync(cancellationToken);
        IReadOnlyList<DeliverableKind> kinds = await ReadDeliverableKindsAsync(teamId, cancellationToken);
        IReadOnlyList<DeliverableKind> counting = kinds.WithoutShadowed(await db.ReadTeamTreeAsync(cancellationToken));
        return TeamPolicies.From(team, new TeamPoliciesReadout(
            dispatchers,
            changes,
            await ReadReviewTypesAsync(teamId, counting, cancellationToken),
            DeliverableKindView.ListOf(counting, kinds.Where(kind => kind.TeamId == teamId).ToList()),
            await db.Forms.OfferedBy(teamId).AnyAsync(cancellationToken)));
    }

    public async Task ChangePoliciesAsync(TeamPoliciesForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await RefuseUnlessPolicyLeadAsync(form.TeamId, cancellationToken);
        await db.ChangeHoldingTeamAsync(form.TeamId, async () =>
        {
            await db.HoldTeamSourceAsync(cancellationToken);
            List<TeamMembership> memberships = await db.TeamMemberships
                .Include(membership => membership.Person)
                .Where(membership => membership.TeamId == form.TeamId)
                .ToListAsync(cancellationToken);
            long[] changedDispatcherIds = DispatchersChangedBy(form, memberships);
            await db.HoldPeopleForAsync(CallerId, changedDispatcherIds, cancellationToken);
            await RefuseUnlessPolicyLeadAsync(form.TeamId, cancellationToken);
            if (changedDispatcherIds.Length > 0)
                await RefuseWhileProviderManagesAsync(cancellationToken);

            Team team = await db.Teams.SingleAsync(candidate => candidate.Id == form.TeamId, cancellationToken);
            if (team.IsLeadOnly != form.IsLeadOnly)
            {
                await policies.RecordAsync(new PolicyEdit(team.Id, TeamPolicy.WhoAssignsInsideTeam, [team.IsLeadOnly.ToString()], [form.IsLeadOnly.ToString()]), cancellationToken);
                team.IsLeadOnly = form.IsLeadOnly;
            }

            if (team.IsClaimingAllowed != form.IsClaimingAllowed)
            {
                await policies.RecordAsync(new PolicyEdit(team.Id, TeamPolicy.MembersMayClaim, [team.IsClaimingAllowed.ToString()], [form.IsClaimingAllowed.ToString()]), cancellationToken);
                team.IsClaimingAllowed = form.IsClaimingAllowed;
            }

            if (team.IsFormRequired != form.IsFormRequired)
            {
                await policies.RecordAsync(new PolicyEdit(team.Id, TeamPolicy.FormRequirement, [team.IsFormRequired.ToString()], [form.IsFormRequired.ToString()]), cancellationToken);
                team.IsFormRequired = form.IsFormRequired;
            }

            if (team.TriageTargetWorkingDays != form.TriageTargetWorkingDays)
            {
                await policies.RecordAsync(new PolicyEdit(team.Id, TeamPolicy.TriageTarget, [team.TriageTargetWorkingDays.ToInvariantString()], [form.TriageTargetWorkingDays.ToInvariantString()]), cancellationToken);
                team.TriageTargetWorkingDays = form.TriageTargetWorkingDays;
            }

            if (changedDispatcherIds.Length > 0)
                await ApplyDispatchersAsync(new DispatcherUpdate(team.Id, memberships, form.DispatcherIds!.ToHashSet()), cancellationToken);

            await db.SaveChangesAsync(cancellationToken);
            await reach.RecordTeamAsync(db, form.TeamId, cancellationToken);
        });
    }

    public async Task SaveReviewTypeAsync(ReviewTypeForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await SaveRowAsync(new RowSave<ReviewType>(db.ReviewTypes, form.TeamId, form.Id, form.Name, new RowRefusals(Refusal.UnknownReviewType, Refusal.DuplicateReviewTypeName), () => new ReviewType { TeamId = form.TeamId }, async type =>
        {
            if (type.DeliverableKindId is { } kindId)
                type.DeliverableKind = await db.DeliverableKinds.SingleAsync(kind => kind.Id == kindId, cancellationToken);

            string[] before = form.Id is null ? [] : ReviewTypeRecord.From(type).ToValues();
            type.DeliverableKind = await FindPreselectedAsync(form, type.DeliverableKind, cancellationToken);
            Fill(type, form);
            string[] after = ReviewTypeRecord.From(type).ToValues();
            if (!before.SequenceEqual(after))
                await policies.RecordAsync(new PolicyEdit(form.TeamId, TeamPolicy.ReviewTypes, before, after), cancellationToken);
        }), cancellationToken);
    }

    public async Task SaveDeliverableKindAsync(DeliverableKindForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        string host = form.LinkHost.Trim().Length == 0 ? string.Empty : DeliverableLink.HostOf(form.LinkHost);
        if (form.LinkHost.Trim().Length > 0 && host.Length == 0)
            throw new RefusedException(Refusal.InvalidLinkHost);

        await SaveRowAsync(new RowSave<DeliverableKind>(db.DeliverableKinds.Current(), form.TeamId, form.Id, form.Name, new RowRefusals(Refusal.UnknownDeliverableKind, Refusal.DuplicateDeliverableKindName), () => NewKind(form), async kind =>
        {
            string name = form.Name.Trim();
            if (name.Length == 0 && !kind.IsBuiltIn)
                throw new RefusedException(Refusal.MissingDeliverableKindName);

            if (form.IsOffered && !kind.IsOffered && kind.IsMirrored && !await db.GitHubConnections.AnyAsync(cancellationToken))
                throw new RefusedException(Refusal.GitHubKindNeedsApp);

            kind.Name = name;
            kind.LinkHost = kind.Carries == DeliverableCarries.Link ? host : string.Empty;
            kind.Icon = form.Icon;
            kind.IsOffered = form.IsOffered;
            kind.IsSetByTeam = true;
        }), cancellationToken);
    }

    public async Task FollowUpperDeliverableKindAsync(long teamId, long kindId, CancellationToken cancellationToken)
    {
        await ChangeAsLeadAsync(teamId, async () =>
        {
            DeliverableKind kind = await db.DeliverableKinds.Include(candidate => candidate.Team)
                                       .SingleOrDefaultAsync(candidate => candidate.Id == kindId && candidate.TeamId == teamId && candidate.IsBuiltIn, cancellationToken)
                                   ?? throw new RefusedException(Refusal.UnknownDeliverableKind);
            if (kind.IsSetByTeam && !kind.IsReplaced)
                db.DeliverableKinds.Add(kind.Replace());
        }, cancellationToken);
    }

    public async Task RemoveReviewTypeAsync(long teamId, long reviewTypeId, CancellationToken cancellationToken)
    {
        await ChangeAsLeadAsync(teamId, async () =>
        {
            ReviewType type = await db.ReviewTypes.Include(candidate => candidate.DeliverableKind).SingleOrDefaultAsync(candidate => candidate.Id == reviewTypeId && candidate.TeamId == teamId, cancellationToken)
                              ?? throw new RefusedException(Refusal.UnknownReviewType);
            await policies.RecordAsync(new PolicyEdit(teamId, TeamPolicy.ReviewTypes, ReviewTypeRecord.From(type).ToValues(), []), cancellationToken);
            db.ReviewTypes.Remove(type);
        }, cancellationToken);
    }

    /// <summary>Makes the type what <paramref name="form" /> says, whose deliverable kind it already has; one that starts with a pull request keeps nothing that GitHub decides.</summary>
    private static void Fill(ReviewType type, ReviewTypeForm form)
    {
        bool isWork = form.Kind == ReviewKind.WorkReview;
        bool isLeftToGitHub = type.DeliverableKind is { IsMirrored: true };
        if (isLeftToGitHub && form.ApprovalsAsked < 1)
            throw new RefusedException(Refusal.InvalidApprovalCount);

        type.Kind = form.Kind;
        type.Name = form.Name.Trim();
        type.Verdicts = !isWork || isLeftToGitHub
            ? VerdictNames.Standard
            : new VerdictNames
            {
                Approve = form.ApproveName.Trim(),
                RequestChanges = form.RequestChangesName.Trim(),
                Reject = form.IsRejectHidden ? string.Empty : form.RejectName.Trim(),
                IsRejectHidden = form.IsRejectHidden,
            };
        type.Outcomes = isWork
            ? DecisionNames.Standard
            : new DecisionNames
            {
                RevisionAsked = form.RevisionName.Trim(),
                Declined = form.IsDeclineHidden ? string.Empty : form.DeclineName.Trim(),
                IsDeclineHidden = form.IsDeclineHidden,
            };
        type.DefaultReviewer = isLeftToGitHub ? DefaultReviewer.PersonBefore : form.DefaultReviewer;
        type.DueWorkingDays = form.DueWorkingDays;
        type.Rule = isLeftToGitHub ? ApprovalRule.AtLeast : isWork ? form.Rule : ApprovalRule.All;
        type.ApprovalsAsked = isLeftToGitHub ? form.ApprovalsAsked ?? Deliverable.DEFAULT_GITHUB_APPROVALS : form.IsCounted ? form.ApprovalsAsked : null;
        type.IsRequired = !isWork && form.IsRequired;
        type.DeliverableKindId = type.DeliverableKind?.Id;
    }

    /// <summary>
    ///     The kind <paramref name="form" /> preselects, null for none; refuses one that the team and the teams above it never had, and a pull request the team does not offer
    ///     unless <paramref name="current" />, which the type preselects now, is one. A replaced one stands for the kind that counts in its place.
    /// </summary>
    private async Task<DeliverableKind?> FindPreselectedAsync(ReviewTypeForm form, DeliverableKind? current, CancellationToken cancellationToken)
    {
        if (form.DeliverableKindId is not { } kindId || form.Kind != ReviewKind.WorkReview)
            return null;

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] teamIds = tree.SelfAndAbove(form.TeamId);
        DeliverableKind kind = await db.DeliverableKinds.SingleOrDefaultAsync(candidate => candidate.Id == kindId && teamIds.Contains(candidate.TeamId), cancellationToken)
                               ?? throw new RefusedException(Refusal.UnknownDeliverableKind);
        if (!kind.IsMirrored || current is { IsMirrored: true })
            return kind;

        IReadOnlyList<DeliverableKind> counting = (await ReadDeliverableKindsAsync(form.TeamId, cancellationToken)).WithoutShadowed(tree);
        long? standingId = counting.IdStandingFor(kind);
        return counting.Any(other => other.Id == standingId && other.IsOffered) ? kind : throw new RefusedException(Refusal.UnknownDeliverableKind);
    }

    private async Task<IReadOnlyList<ReviewTypeView>> ReadReviewTypesAsync(long teamId, IReadOnlyList<DeliverableKind> countingKinds, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] teamIds = tree.SelfAndAbove(teamId);
        List<ReviewType> types = await db.ReviewTypes.AsNoTracking().Include(type => type.Team).Include(type => type.DeliverableKind)
            .Where(type => teamIds.Contains(type.TeamId))
            .ToListAsync(cancellationToken);
        return types
            .OrderBy(type => Array.IndexOf(teamIds, type.TeamId))
            .ThenBy(type => type.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(type => type.Id)
            .Select(type => ReviewTypeView.From(type, countingKinds.IdStandingFor(type.DeliverableKind)))
            .ToList();
    }

    private static DeliverableKind NewKind(DeliverableKindForm form) =>
        form.Carries.IsMirrored()
            ? throw new RefusedException(Refusal.DeliverableKindNotAddable)
            : new DeliverableKind { TeamId = form.TeamId, Carries = form.Carries };

    /// <summary>The kinds of the team with <paramref name="teamId" /> and the teams above it, its own first.</summary>
    private async Task<IReadOnlyList<DeliverableKind>> ReadDeliverableKindsAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] teamIds = tree.SelfAndAbove(teamId);
        List<DeliverableKind> kinds = await db.DeliverableKinds.Current().AsNoTracking().Include(kind => kind.Team)
            .Where(kind => teamIds.Contains(kind.TeamId))
            .ToListAsync(cancellationToken);
        return kinds
            .OrderBy(kind => Array.IndexOf(teamIds, kind.TeamId))
            .ThenBy(kind => kind.IsBuiltIn ? 0 : 1)
            .ThenBy(kind => kind.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(kind => kind.Id)
            .ToList();
    }

    /// <summary>Adds or changes one of a team's own policy rows, holding the team, refusing a name another of its rows has, and tells nobody.</summary>
    private async Task SaveRowAsync<TRow>(RowSave<TRow> save, CancellationToken cancellationToken) where TRow : class, ITeamPolicyRow
    {
        await ChangeAsLeadAsync(save.TeamId, async () =>
        {
            List<TRow> own = await save.Rows.Where(row => row.TeamId == save.TeamId).ToListAsync(cancellationToken);
            TRow saved = save.Id is { } id
                ? own.SingleOrDefault(candidate => candidate.Id == id) ?? throw new RefusedException(save.Refusals.Unknown)
                : save.Create();
            string name = save.Name.Trim();
            if (name.Length > 0 && own.Any(other => other != saved && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase)))
                throw new RefusedException(save.Refusals.Duplicate);

            await save.ApplyAsync(saved);
            if (save.Id is null)
                db.Set<TRow>().Add(saved);
        }, cancellationToken);
    }

    /// <summary>
    ///     Makes <paramref name="change" /> while holding its team, the Team source, the projects its person owns, the caller and the person, then saves what it changed; refuses unless the caller may manage
    ///     the team's members and Hasana keeps them.
    /// </summary>
    private async Task ChangeMembersAsync(MemberChange change, CancellationToken cancellationToken)
    {
        await RefuseUnlessManagerAsync(change.TeamId, Refusal.MembershipChangeNotAllowed, cancellationToken);
        await RefuseWhileProviderManagesAsync(cancellationToken);
        await db.ChangeHoldingTeamAsync(change.TeamId, async () =>
        {
            await db.HoldTeamSourceAsync(cancellationToken);
            await db.HoldProjectsOwnedByAsync([change.PersonId], cancellationToken);
            await db.HoldPeopleForAsync(CallerId, [change.PersonId], cancellationToken);
            await RefuseUnlessManagerAsync(change.TeamId, Refusal.MembershipChangeNotAllowed, cancellationToken);
            await RefuseWhileProviderManagesAsync(cancellationToken);
            List<TeamMembership> memberships = await db.TeamMemberships
                .Include(membership => membership.Person)
                .Where(membership => membership.TeamId == change.TeamId)
                .ToListAsync(cancellationToken);
            if (!await change.ApplyAsync(memberships))
                return;

            await db.SaveChangesAsync(cancellationToken);
            await reach.RecordTeamAsync(db, change.TeamId, cancellationToken);
        });
    }

    /// <summary>Runs <paramref name="change" /> while holding the team with <paramref name="teamId" /> and the caller, then saves; refuses unless the caller leads the team.</summary>
    private async Task ChangeAsLeadAsync(long teamId, Func<Task> change, CancellationToken cancellationToken)
    {
        await RefuseUnlessPolicyLeadAsync(teamId, cancellationToken);
        await db.ChangeHoldingTeamAsync(teamId, async () =>
        {
            await db.HoldPersonSharedAsync(CallerId, cancellationToken);
            await RefuseUnlessPolicyLeadAsync(teamId, cancellationToken);
            await change();
            await db.SaveChangesAsync(cancellationToken);
            await reach.RecordTeamAsync(db, teamId, cancellationToken);
        });
    }

    /// <summary>The ids of the people <paramref name="form" /> makes Dispatchers or stops from being one, given the team's <paramref name="memberships" />.</summary>
    private static long[] DispatchersChangedBy(TeamPoliciesForm form, IEnumerable<TeamMembership> memberships)
    {
        if (form.DispatcherIds is null)
            return [];

        HashSet<long> changed = form.DispatcherIds.ToHashSet();
        changed.SymmetricExceptWith(memberships.Where(IsActiveDispatcher).Select(membership => membership.PersonId));
        return changed.ToArray();
    }

    /// <summary>Refuses unless the caller may move teams and <paramref name="form" /> puts a team at the top of the tree or below one that is not below it.</summary>
    private async Task RefuseUnlessMovableAsync(MoveTeamForm form, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(form.TeamId) || (form.ParentId is { } parentId && !tree.Contains(parentId)))
            throw new RefusedException(Refusal.UnknownTeam);
        if (!tree.RightsIn(form.TeamId, await db.ReadStandingAsync(CallerId, cancellationToken)).Has(TeamRight.Move))
            throw new RefusedException(Refusal.TeamMoveNotAllowed);
        if (form.ParentId is { } parent && tree.IsSameOrBelow(parent, form.TeamId))
            throw new RefusedException(Refusal.TeamBelowItself);
    }

    /// <summary>Refuses unless the caller may create a team below the one with <paramref name="parentId" />, or at the top of the tree when it is null.</summary>
    private async Task RefuseUnlessCreatorAsync(long? parentId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        WorkspaceStanding standing = await db.ReadStandingAsync(CallerId, cancellationToken);
        if (parentId is { } unknownId && !tree.Contains(unknownId))
            throw new RefusedException(Refusal.UnknownTeam);

        bool isAllowed = parentId is { } parent ? tree.RightsIn(parent, standing).Has(TeamRight.CreateSubTeam) : standing.IsWorkspaceAdmin;
        if (!isAllowed)
            throw new RefusedException(Refusal.TeamCreationNotAllowed);
    }

    private async Task RefuseUnlessPolicyLeadAsync(long teamId, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);
        if (!tree.RightsIn(teamId, await db.ReadStandingAsync(CallerId, cancellationToken)).Has(TeamRight.Lead))
            throw new RefusedException(Refusal.TeamPolicyChangeNotAllowed);
    }

    private async Task ApplyDispatchersAsync(DispatcherUpdate update, CancellationToken cancellationToken)
    {
        DispatcherSnapshot previousDispatchers = DispatchersAmong(update.Memberships);
        List<long> missingIds = update.DesiredIds.Where(id => update.Memberships.All(membership => membership.PersonId != id)).ToList();
        Dictionary<long, Person> addedPeople = missingIds.Count == 0
            ? []
            : await db.People.AsNoTracking().Where(person => missingIds.Contains(person.Id) && person.DeactivatedAt == null).ToDictionaryAsync(person => person.Id, cancellationToken);
        if (addedPeople.Count != missingIds.Count)
            throw new RefusedException(Refusal.UnknownPerson);

        foreach (TeamMembership membership in update.Memberships.Where(candidate => IsActiveDispatcher(candidate) && !update.DesiredIds.Contains(candidate.PersonId)))
            membership.Role = TeamRole.Member;

        foreach (long personId in update.DesiredIds)
        {
            TeamMembership? existing = update.Memberships.FirstOrDefault(candidate => candidate.PersonId == personId);
            if (existing is null)
                AddMembership(new NewMembership(update.TeamId, addedPeople[personId], TeamRole.Dispatcher, update.Memberships));
            else if (existing.Role != TeamRole.Lead)
                existing.Role = TeamRole.Dispatcher;
        }

        await RecordDispatcherChangeIfChangedAsync(new DispatcherChange(update.TeamId, previousDispatchers, update.Memberships), cancellationToken);
    }

    private void AddMembership(NewMembership addedMembership)
    {
        TeamMembership added = new()
        {
            TeamId = addedMembership.TeamId,
            PersonId = addedMembership.Person.Id,
            Role = addedMembership.Role,
            Person = addedMembership.Person,
        };
        db.Entry(addedMembership.Person).State = EntityState.Unchanged;
        db.TeamMemberships.Add(added);
        addedMembership.Memberships.Add(added);
    }

    private async Task RecordDispatcherChangeIfChangedAsync(DispatcherChange change, CancellationToken cancellationToken)
    {
        DispatcherSnapshot current = DispatchersAmong(change.Memberships);
        if (!change.Previous.Ids.SequenceEqual(current.Ids))
            await policies.RecordAsync(new PolicyEdit(change.TeamId, TeamPolicy.Dispatchers, change.Previous.Names, current.Names), cancellationToken);
    }

    /// <summary>Whether <paramref name="membership" />, its person loaded, makes someone who is not deactivated a Dispatcher.</summary>
    private static bool IsActiveDispatcher(TeamMembership membership) => membership.Role == TeamRole.Dispatcher && !membership.Person.IsDeactivated;

    private static DispatcherSnapshot DispatchersAmong(IEnumerable<TeamMembership> memberships)
    {
        List<TeamMembership> dispatchers = memberships
            .Where(IsActiveDispatcher)
            .OrderBy(membership => membership.Person.Name, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(membership => membership.PersonId)
            .ToList();
        return new DispatcherSnapshot(
            dispatchers.Select(membership => membership.PersonId).Order().ToArray(),
            dispatchers.Select(membership => membership.Person.Name).ToArray());
    }

    /// <summary>Refuses with <see cref="Refusal.MembershipsFollowProvider" /> while the Team source is the provider's groups.</summary>
    private async Task RefuseWhileProviderManagesAsync(CancellationToken cancellationToken)
    {
        if (await db.ReadTeamSourceAsync(cancellationToken) == TeamSource.ProviderGroups)
            throw new RefusedException(Refusal.MembershipsFollowProvider);
    }

    /// <summary>Refuses unless the caller may manage the members of <paramref name="teamId" />.</summary>
    private async Task RefuseUnlessManagerAsync(long teamId, Refusal refusal, CancellationToken cancellationToken)
    {
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!tree.Contains(teamId))
            throw new RefusedException(Refusal.UnknownTeam);
        if (!tree.RightsIn(teamId, await db.ReadStandingAsync(CallerId, cancellationToken)).Has(TeamRight.ManageMembers))
            throw new RefusedException(refusal);
    }

    private readonly record struct DispatcherChange(long TeamId, DispatcherSnapshot Previous, List<TeamMembership> Memberships);

    private readonly record struct DispatcherSnapshot(long[] Ids, string[] Names);

    private readonly record struct DispatcherUpdate(long TeamId, List<TeamMembership> Memberships, HashSet<long> DesiredIds);

    /// <summary>What <paramref name="ApplyAsync" /> does to a team's memberships about one person; it answers whether it changed anything.</summary>
    private readonly record struct MemberChange(long TeamId, long PersonId, Func<List<TeamMembership>, Task<bool>> ApplyAsync);

    private readonly record struct NewMembership(long TeamId, Person Person, TeamRole Role, List<TeamMembership> Memberships);
}
