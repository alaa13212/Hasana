using Hasana.Application.Import;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Import;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class AsanaMappingService(HasanaDbContext db, ICurrentSession session, ICurrentPerson currentPerson, IMappingSigners signers, INoticeProducer notices, TimeProvider clock) : IAsanaMappingService
{
    public async Task<AsanaMappingView> GetAsync(CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        AsanaMappingView view = await ViewAsync(caller, cancellationToken);
        if (!caller.IsWorkspaceAdmin && view.Projects.Count == 0)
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
            ProjectMapping row = await FindAsync(choice.ProjectId, cancellationToken);
            if (!await db.Teams.AnyAsync(team => team.Id == teamId, cancellationToken))
                throw new RefusedException(Refusal.UnknownTeam);

            if (row.TeamId == teamId)
                return;

            row.ChangeTeam(teamId);
            await TellSignersAsync(new MappingAwaitingTeam(admin.Id, teamId, 1), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(admin, cancellationToken);
    }

    public async Task<AsanaMappingView> SignOffAsync(ProjectSignOff signOff, CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        await db.ChangeHoldingImportAsync(async () =>
        {
            ProjectMapping row = await FindSignableAsync(signOff.ProjectId, caller, cancellationToken);
            row.Approve(new MappingDecision(caller.Id, clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(caller, cancellationToken);
    }

    public async Task<AsanaMappingView> SendBackAsync(ProjectSendBack sendBack, CancellationToken cancellationToken)
    {
        Person caller = await ReadCallerAsync(cancellationToken);
        RefusalRules.Enforce(sendBack);
        await db.ChangeHoldingImportAsync(async () =>
        {
            ProjectMapping row = await FindSignableAsync(sendBack.ProjectId, caller, cancellationToken);
            row.SendBack(new MappingDecision(caller.Id, clock.GetUtcNow()), sendBack.Note);
            await notices.ProduceMappingSentBackAsync(new MappingSentBack(caller.Id, row.Project.Name), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(caller, cancellationToken);
    }

    public async Task<AsanaMappingView> CreateTeamAsync(NewMappedTeamForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string name = new(form.AsanaTeamName.Where(character => !char.IsControl(character)).ToArray());
        name = name.Trim().CutTo(DisplayName.MAX_LENGTH);
        await db.ChangeHoldingImportAsync(async () =>
        {
            List<ProjectMapping> rows = await db.ProjectMappings.Where(row => row.TeamId == null && row.AsanaTeamName == form.AsanaTeamName).ToListAsync(cancellationToken);
            if (rows.Count == 0 || name.Length == 0)
                throw new RefusedException(Refusal.UnknownAsanaTeam);

            Team team = db.Teams.Add(new Team { Name = name, CreatedAt = clock.GetUtcNow() }).Entity;
            await db.SaveChangesAsync(cancellationToken);
            foreach (ProjectMapping row in rows)
                row.ChangeTeam(team.Id);

            await TellSignersAsync(new MappingAwaitingTeam(admin.Id, team.Id, rows.Count), cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(admin, cancellationToken);
    }

    public async Task<AsanaMappingView> ChooseArrivalAsync(UserArrivalChoice choice, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(choice);
        await db.ChangeHoldingImportAsync(async () =>
        {
            AsanaUser user = await db.AsanaUsers.SingleOrDefaultAsync(candidate => candidate.Id == choice.UserId, cancellationToken)
                             ?? throw new RefusedException(Refusal.UnknownAsanaUser);
            if (user.IsArrivalFixed || await db.People.AnyAsync(person => person.Email == user.Email, cancellationToken))
                throw new RefusedException(Refusal.AsanaUserArrivalFixed);

            user.Arrival = choice.Arrival;
            await db.SaveChangesAsync(cancellationToken);
        });
        return await ViewAsync(admin, cancellationToken);
    }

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
        if (row.TeamId is not { } teamId)
            throw new RefusedException(Refusal.ProjectHasNoTeam);

        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync([teamId], cancellationToken);
        if (!signersOf[teamId].PersonIds.Contains(caller.Id))
            throw new RefusedException(Refusal.NotMappingSigner);

        return row;
    }

    /// <summary>Tells the signers of the team that as many rows as <paramref name="awaiting" /> says await them, apart from the admin who sent the rows there.</summary>
    private async Task TellSignersAsync(MappingAwaitingTeam awaiting, CancellationToken cancellationToken)
    {
        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync([awaiting.TeamId], cancellationToken);
        Dictionary<long, int> rowsBySigner = signersOf[awaiting.TeamId].PersonIds.ToDictionary(personId => personId, _ => awaiting.Rows);
        await notices.ProduceMappingAwaitsSignOffAsync(new MappingAwaiting(awaiting.ActorId, rowsBySigner, ShouldIncludeActor: false), cancellationToken);
    }

    private async Task<AsanaMappingView> ViewAsync(Person caller, CancellationToken cancellationToken)
    {
        List<ProjectMapping> rows = await db.ProjectMappings.AsNoTracking().Include(row => row.Project).Include(row => row.Team).Include(row => row.DecidedBy)
            .Where(row => !row.Project.IsExcluded && !row.Project.IsUnavailable)
            .OrderBy(row => row.Project.Name).ThenBy(row => row.ProjectId).ToListAsync(cancellationToken);
        Dictionary<long, MappingSigner> signersOf = await signers.ReadAsync(rows.Select(row => row.TeamId).OfType<long>().Distinct().ToList(), cancellationToken);
        long[] signerIds = signersOf.Values.Where(signer => !signer.IsAdmins).SelectMany(signer => signer.PersonIds).Distinct().ToArray();
        Dictionary<long, PersonSummary> named = (await db.People.AsNoTracking().Where(person => signerIds.Contains(person.Id)).ToListAsync(cancellationToken))
            .ToDictionary(person => person.Id, PersonSummary.From);
        List<ProjectMappingRow> views = rows.Select(row => RowOf(row, new Readers(signersOf, named, caller))).Where(view => caller.IsWorkspaceAdmin || view.CanSignOff).ToList();
        if (!caller.IsWorkspaceAdmin)
            return new AsanaMappingView(views, [], []);

        List<UnmatchedAsanaTeam> unmatched = rows.Where(row => row is { TeamId: null, AsanaTeamName: not null }).GroupBy(row => row.AsanaTeamName!)
            .Select(group => new UnmatchedAsanaTeam(group.Key, group.Count())).OrderBy(team => team.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        return new AsanaMappingView(views, unmatched, await ReadUsersAsync(cancellationToken));
    }

    private static ProjectMappingRow RowOf(ProjectMapping row, Readers readers)
    {
        (Dictionary<long, MappingSigner> signersOf, Dictionary<long, PersonSummary> named, Person caller) = readers;
        MappingSigner? signer = row.TeamId is { } teamId ? signersOf[teamId] : null;
        IReadOnlyList<PersonSummary> leads = signer is { IsAdmins: false } ? signer.Value.PersonIds.Select(id => named[id]).OrderBy(lead => lead.Name, StringComparer.CurrentCultureIgnoreCase).ToList() : [];
        return new ProjectMappingRow(row.ProjectId, row.Project.Name, row.Project.IsArchived, row.AsanaTeamName, row.TeamId, row.Team?.Name, row.SignOff, row.Note,
            row.DecidedBy is null ? null : PersonSummary.From(row.DecidedBy), row.DecidedAt, leads, signer is { IsAdmins: true }, signer?.PersonIds.Contains(caller.Id) ?? false);
    }

    private async Task<IReadOnlyList<AsanaUserRow>> ReadUsersAsync(CancellationToken cancellationToken)
    {
        var joined = await (from user in db.AsanaUsers.AsNoTracking()
                            join person in db.People.AsNoTracking() on user.Email equals person.Email into matches
                            from person in matches.DefaultIfEmpty()
                            orderby user.Name, user.Id
                            select new { User = user, Person = person })
            .ToListAsync(cancellationToken);
        return joined.Select(row => new AsanaUserRow(row.User.Id, row.User.Name, row.User.Email, row.User.IsGuest, row.User.IsActive, ArrivalOf(row.User, row.Person),
            row.Person is null ? null : PersonSummary.From(row.Person), row.Person?.IsDeactivated ?? false, row.Person is null && !row.User.IsArrivalFixed)).ToList();
    }

    /// <summary>How the user arrives; null for one who joins an active person, whom nothing is made for.</summary>
    private static PersonArrival? ArrivalOf(AsanaUser user, Person? person) => person switch
    {
        null => user.Arrival,
        { IsDeactivated: true } => PersonArrival.Deactivated,
        _ => null,
    };

    private readonly record struct MappingAwaitingTeam(long ActorId, long TeamId, int Rows);

    /// <summary>What a row's view reads besides the row: who signs each team, the signers by name and the caller.</summary>
    private readonly record struct Readers(Dictionary<long, MappingSigner> SignersOf, Dictionary<long, PersonSummary> Named, Person Caller);
}
