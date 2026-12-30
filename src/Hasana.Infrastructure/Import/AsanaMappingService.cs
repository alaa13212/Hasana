using Hasana.Application.Import;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaMappingService(HasanaDbContext db, ICurrentSession session, ICurrentPerson currentPerson, IMappingSigners signers, IMappingNotices notices, IPortfolioRows portfolioRows, IGoalRows goalRows, TimeProvider clock) : IAsanaMappingService
{
    public async Task<AsanaMappingView> GetAsync(AsanaMappingQuery query, CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        AsanaMappingView view = await ViewAsync(caller, query, cancellationToken);
        if (!caller.IsWorkspaceAdmin && view.ProjectCount == 0 && !await HasHadPartAsync(caller, cancellationToken))
            throw new RefusedException(Refusal.NotWorkspaceAdmin);

        return view;
    }

    public async Task<AsanaMappingView> ChangeTeamAsync(ProjectTeamChoice choice, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(choice);
        long teamId = choice.TeamId!.Value;
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            ProjectMapping row = await FindAsync(choice.ProjectId, cancellationToken);
            await db.RequireTeamInUseAsync(teamId, cancellationToken);
            if (row.TeamId == teamId)
                return;

            row.ChangeTeam(teamId);
            await SaveAndSyncNoticesAsync(admin.Id, cancellationToken);
        });
        return await ViewAsync(admin, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> ChangePortfolioTeamAsync(PortfolioTeamChoice choice, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(choice);
        await ChangeWhileNotLoadingAsync(choice.TeamId!.Value, async () => (await db.AsanaPortfolios.SingleOrDefaultAsync(row => row.Id == choice.PortfolioId && !row.IsArchived, cancellationToken)
                                                                            ?? throw new RefusedException(Refusal.UnknownPortfolio)).TeamId = choice.TeamId, cancellationToken);
        return await ViewAsync(admin, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> ChangeGoalTeamAsync(GoalTeamChoice choice, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(choice);
        await ChangeWhileNotLoadingAsync(choice.TeamId!.Value, async () => (await db.AsanaGoalTeams.SingleOrDefaultAsync(row => row.Id == choice.GoalTeamId, cancellationToken)
                                                                            ?? throw new RefusedException(Refusal.UnknownAsanaTeam)).TeamId = choice.TeamId, cancellationToken);
        return await ViewAsync(admin, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> ChangeKindAsync(ProjectKindChoice choice, CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        RefusalRules.Enforce(choice);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            ProjectMapping row = await FindAsync(choice.ProjectId, cancellationToken);
            bool isSigner = await IsSignerAsync(row, caller, cancellationToken);
            if (!caller.IsWorkspaceAdmin && !isSigner)
                throw new RefusedException(Refusal.NotMappingSigner);

            row.ChangeKind(choice.Kind, isSigner);
            await SaveAndSyncNoticesAsync(caller.Id, cancellationToken);
        });
        return await ViewAsync(caller, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> SignOffAsync(ProjectSignOff signOff, CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            ProjectMapping row = await FindSignableAsync(signOff.ProjectId, caller, cancellationToken);
            row.Approve(new MappingDecision(caller.Id, clock.GetUtcNow()));
            await SaveAndSyncNoticesAsync(caller.Id, cancellationToken);
        });
        return await ViewAsync(caller, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> SendBackAsync(ProjectSendBack sendBack, CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        RefusalRules.Enforce(sendBack);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            ProjectMapping row = await FindSignableAsync(sendBack.ProjectId, caller, cancellationToken);
            row.SendBack(new MappingDecision(caller.Id, clock.GetUtcNow()), sendBack.Note);
            await db.SaveChangesAsync(cancellationToken);
            await notices.TellSentBackAsync(new MappingSentBack(caller.Id, row.ProjectId), cancellationToken);
            await SaveAndSyncNoticesAsync(caller.Id, cancellationToken);
        });
        return await ViewAsync(caller, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> CreateTeamAsync(NewMappedTeamForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string name = form.AsanaTeamName.AsPlainName(DisplayName.MAX_LENGTH);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            List<ProjectMapping> rows = await db.ProjectMappings.Where(row => row.TeamId == null && row.AsanaTeamName == form.AsanaTeamName).ToListAsync(cancellationToken);
            if (rows.Count == 0 || name.Length == 0)
                throw new RefusedException(Refusal.UnknownAsanaTeam);

            Team team = db.Teams.Add(new Team { Name = name, CreatedAt = clock.GetUtcNow() }).Entity;
            db.DeliverableKinds.AddRange(DeliverableKind.BuiltInFor(team));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            foreach (ProjectMapping row in rows)
                row.ChangeTeam(team.Id);

            await SaveAndSyncNoticesAsync(admin.Id, cancellationToken);
        });
        return await ViewAsync(admin, new AsanaMappingQuery(), cancellationToken);
    }

    public async Task<AsanaMappingView> ChooseArrivalAsync(UserArrivalChoice choice, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(choice);
        await db.ChangeHoldingImportAsync(async () =>
        {
            await db.RequireOpenImportAsync(cancellationToken);
            AsanaUser user = await db.AsanaUsers.SingleOrDefaultAsync(candidate => candidate.Id == choice.UserId, cancellationToken)
                             ?? throw new RefusedException(Refusal.UnknownAsanaUser);
            if (user.IsArrivalFixed || user.PersonId is not null || await db.People.AnyAsync(person => person.Email == user.Email, cancellationToken))
                throw new RefusedException(Refusal.AsanaUserArrivalFixed);

            user.ChooseArrival(choice.Arrival);
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return await ViewAsync(admin, new AsanaMappingQuery(), cancellationToken);
    }

    /// <summary>Runs <paramref name="send" />, which sends a row to the team with <paramref name="teamId" />, and saves as a workspace admin; refuses while a load runs and once the import is closed.</summary>
    private Task ChangeWhileNotLoadingAsync(long teamId, Func<Task> send, CancellationToken cancellationToken) => db.ChangeHoldingImportAsync(async () =>
    {
        await db.RequireOpenImportAsync(cancellationToken);
        await db.RefuseWhileLoadingAsync(cancellationToken);
        await send();
        await db.RequireTeamInUseAsync(teamId, cancellationToken);
        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
    });

    private async Task<Person> ReadCallerAsync(CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return await db.People.AsNoTracking().SingleOrDefaultAsync(person => person.Id == personId && person.DeactivatedAt == null, cancellationToken)
               ?? throw new RefusedException(Refusal.NotWorkspaceAdmin);
    }

    private async Task<ProjectMapping> FindAsync(long projectId, CancellationToken cancellationToken) =>
        await db.ProjectMappings.Include(row => row.Project).SingleOrDefaultAsync(row => row.ProjectId == projectId, cancellationToken)
        ?? throw new RefusedException(Refusal.UnknownAsanaProject);

    /// <summary>The row of the project when <paramref name="caller" /> may decide on it.</summary>
    private async Task<ProjectMapping> FindSignableAsync(long projectId, Person caller, CancellationToken cancellationToken)
    {
        ProjectMapping row = await FindAsync(projectId, cancellationToken);
        if (row.TeamId is null)
            throw new RefusedException(Refusal.ProjectHasNoTeam);

        if (!await IsSignerAsync(row, caller, cancellationToken))
            throw new RefusedException(Refusal.NotMappingSigner);

        return row;
    }

    /// <summary>Whether <paramref name="caller" /> is among those who sign <paramref name="row" />, which nobody does while it has no team.</summary>
    private async Task<bool> IsSignerAsync(ProjectMapping row, Person caller, CancellationToken cancellationToken) =>
        row.TeamId is { } teamId && (await signers.ReadAsync([teamId], cancellationToken))[teamId].PersonIds.Contains(caller.Id);

    /// <summary>Saves the change to the rows and makes the notices about them true to it, telling the person who made it nothing.</summary>
    private async Task SaveAndSyncNoticesAsync(long actorId, CancellationToken cancellationToken)
    {
        await db.SaveChangesAsync(cancellationToken);
        await notices.SyncAsync(actorId, isActorTold: false, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Whether <paramref name="caller" /> leads a team or signed off or sent back a row, so was or is asked to.</summary>
    private async Task<bool> HasHadPartAsync(Person caller, CancellationToken cancellationToken) =>
        await db.TeamMemberships.AnyAsync(membership => membership.PersonId == caller.Id && membership.Role == TeamRole.Lead, cancellationToken)
        || await db.ProjectMappings.AnyAsync(row => row.DecidedById == caller.Id, cancellationToken);

    private async Task<AsanaMappingView> ViewAsync(Person caller, AsanaMappingQuery query, CancellationToken cancellationToken)
    {
        IQueryable<ProjectMapping> shown = db.ProjectMappings.AsNoTracking().Crawled();
        if (!caller.IsWorkspaceAdmin)
        {
            long[] teamIds = await ReadTeamsSignedByAsync(caller, shown, cancellationToken);
            shown = shown.Where(row => row.TeamId != null && teamIds.Contains(row.TeamId.Value));
        }

        bool isClosed = await db.AsanaImports.AnyAsync(import => import.ClosedAt != null, cancellationToken);
        int projectCount = await shown.CountAsync(cancellationToken);
        List<ProjectMapping> rows = await shown.Include(row => row.Project).Include(row => row.Team).Include(row => row.DecidedBy)
            .OrderBy(row => row.Project.Name).ThenBy(row => row.ProjectId).Take(PagesOf(query.ProjectPages)).ToListAsync(cancellationToken);
        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync(rows.Select(row => row.TeamId).OfType<long>().Distinct().ToList(), cancellationToken);
        long[] signerIds = signersOf.Values.Where(signer => !signer.IsAdmins).SelectMany(signer => signer.PersonIds).Distinct().ToArray();
        Dictionary<long, PersonSummary> named = (await db.People.AsNoTracking().Where(person => signerIds.Contains(person.Id)).ToListAsync(cancellationToken))
            .ToDictionary(person => person.Id, PersonSummary.From);
        AsanaMappingProjects projects = new(rows.Select(row => RowOf(row, new SigningContext(signersOf, named, caller))).ToList(), projectCount, isClosed)
        {
            AwaitingCount = await shown.CountAsync(row => row.SignOff == MappingSignOff.Awaiting, cancellationToken),
            SentBackCount = await shown.CountAsync(row => row.SignOff == MappingSignOff.SentBack, cancellationToken),
        };
        if (!caller.IsWorkspaceAdmin)
            return AsanaMappingView.From(projects, AsanaMappingAdminPart.HIDDEN);

        List<UnmatchedAsanaTeam> unmatched = (await shown.Where(row => row.TeamId == null && row.AsanaTeamName != null).GroupBy(row => row.AsanaTeamName!)
                .Select(group => new UnmatchedAsanaTeam(group.Key, group.Count())).ToListAsync(cancellationToken))
            .OrderBy(team => team.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return AsanaMappingView.From(projects, new AsanaMappingAdminPart(unmatched, await ReadUsersAsync(query, cancellationToken), await db.AsanaUsers.CountAsync(cancellationToken))
        {
            Portfolios = await ReadPortfoliosAsync(query, cancellationToken),
            PortfolioCount = await db.AsanaPortfolios.CountAsync(portfolio => !portfolio.IsArchived, cancellationToken),
            GoalTeams = await ReadGoalTeamsAsync(query, cancellationToken),
            GoalTeamCount = await db.AsanaGoalTeams.CountAsync(cancellationToken),
        });
    }

    /// <summary>The teams among those of <paramref name="rows" /> whose rows <paramref name="caller" /> signs.</summary>
    private async Task<long[]> ReadTeamsSignedByAsync(Person caller, IQueryable<ProjectMapping> rows, CancellationToken cancellationToken)
    {
        List<long> teamIds = await rows.Where(row => row.TeamId != null).Select(row => row.TeamId!.Value).Distinct().ToListAsync(cancellationToken);
        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync(teamIds, cancellationToken);
        return signersOf.Where(pair => pair.Value.PersonIds.Contains(caller.Id)).Select(pair => pair.Key).ToArray();
    }

    private static int PagesOf(int pages) => Math.Clamp(pages, 1, AsanaMappingQuery.MAX_PAGES) * AsanaMappingQuery.PAGE_SIZE;

    private static ProjectMappingRow RowOf(ProjectMapping row, SigningContext context)
    {
        (Dictionary<long, MappingSigner> signersOf, Dictionary<long, PersonSummary> named, Person caller) = context;
        MappingSigner? signer = row.TeamId is { } teamId ? signersOf[teamId] : null;
        IReadOnlyList<PersonSummary> leads = signer is { IsAdmins: false } ? signer.Value.PersonIds.Select(id => named[id]).OrderBy(lead => lead.Name, StringComparer.CurrentCultureIgnoreCase).ToList() : [];
        return ProjectMappingRow.From(row, new MappingRowSigners(leads, signer is { IsAdmins: true }, signer?.PersonIds.Contains(caller.Id) ?? false));
    }

    private async Task<IReadOnlyList<PortfolioMappingRow>> ReadPortfoliosAsync(AsanaMappingQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<PortfolioTeam> rows = await portfolioRows.ReadAsync(db.AsanaPortfolios.Where(portfolio => !portfolio.IsArchived)
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).Take(PagesOf(query.PortfolioPages)), cancellationToken);
        Dictionary<long, Team> teams = await ReadTeamsAsync(rows.Select(row => row.TeamId), cancellationToken);
        return rows.Select(row => PortfolioMappingRow.From(row.Portfolio, row.TeamId is { } teamId ? teams[teamId] : null)).ToList();
    }

    private async Task<IReadOnlyList<GoalTeamMappingRow>> ReadGoalTeamsAsync(AsanaMappingQuery query, CancellationToken cancellationToken)
    {
        IReadOnlyList<GoalTeam> rows = await goalRows.ReadAsync(db.AsanaGoalTeams.OrderBy(row => row.Name).ThenBy(row => row.Id).Take(PagesOf(query.GoalTeamPages)), cancellationToken);
        Dictionary<long, Team> teams = await ReadTeamsAsync(rows.Select(row => row.TeamId), cancellationToken);
        return rows.Select(row => GoalTeamMappingRow.From(row.Row, row.TeamId is { } teamId ? teams[teamId] : null)).ToList();
    }

    /// <summary>The teams with the ids among <paramref name="ids" />, by id.</summary>
    private Task<Dictionary<long, Team>> ReadTeamsAsync(IEnumerable<long?> ids, CancellationToken cancellationToken)
    {
        long[] given = ids.OfType<long>().Distinct().ToArray();
        return db.Teams.AsNoTracking().Where(team => given.Contains(team.Id)).ToDictionaryAsync(team => team.Id, cancellationToken);
    }

    private async Task<IReadOnlyList<AsanaUserRow>> ReadUsersAsync(AsanaMappingQuery query, CancellationToken cancellationToken)
    {
        var joined = await (from user in db.AsanaUsers.AsNoTracking()
                            from person in db.People.AsNoTracking().Where(person => person.Id == user.PersonId || (user.PersonId == null && person.Email == user.Email)).DefaultIfEmpty()
                            orderby user.Name, user.Id
                            select new { User = user, Person = person })
            .Take(PagesOf(query.UserPages))
            .ToListAsync(cancellationToken);
        return joined.Select(row => AsanaUserRow.From(row.User, row.Person)).ToList();
    }

    /// <summary>What a row's view reads besides the row: who signs each team, the signers by name and the caller.</summary>
    private readonly record struct SigningContext(Dictionary<long, MappingSigner> SignersOf, Dictionary<long, PersonSummary> Named, Person Caller);
}
