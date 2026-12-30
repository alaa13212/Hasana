using Hasana.Application.Refusals;
using Hasana.Application.TeamSources;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.TeamSources;

internal sealed class TeamSourceService(HasanaDbContext db, ICurrentPerson currentPerson, IChangeList changes, TimeProvider clock) : ITeamSourceService
{
    public async Task<TeamSourceSettings> GetAsync(CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await ReadAsync(admin, cancellationToken);
    }

    public async Task<TeamSourceSettings> SwitchAsync(TeamSourceSwitch change, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(change);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Organisation organisation = await db.Organisations.FromSql($"SELECT * FROM organisations FOR UPDATE").SingleAsync(cancellationToken);
        if (organisation.TeamSource != change.Source)
        {
            await RefuseUnlessReadyAsync(admin, change.Source, cancellationToken);
            changes.Add(admin, new OrganisationSettingChange
            {
                Setting = OrganisationSetting.TeamSource,
                From = [organisation.TeamSource.ToString()],
                To = [change.Source.ToString()],
            });
            organisation.TeamSource = change.Source;
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await ReadAsync(admin, cancellationToken);
    }

    public async Task<TeamSourceSettings> MapGroupAsync(GroupMappingForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        long? teamId = form.IsWorkspaceAdmin ? null : form.TeamId;
        Team? team = teamId is null ? null : await db.Teams.SingleOrDefaultAsync(candidate => candidate.Id == teamId, cancellationToken);
        if (!form.IsWorkspaceAdmin && team is null)
            throw new RefusedException(Refusal.UnknownTeam);

        string group = form.Group.Trim();
        TeamRole? role = form.IsWorkspaceAdmin ? null : form.Role;
        GroupMapping? existing = await db.GroupMappings.SingleOrDefaultAsync(mapping => mapping.Group == group && mapping.TeamId == teamId, cancellationToken);
        if (existing is null)
        {
            GroupMapping added = new() { Group = group, TeamId = teamId, Role = role };
            db.GroupMappings.Add(added);
            changes.Add(admin, MappingChange([], added.Describe(team?.Name)));
        }
        else if (existing.Role != role)
        {
            string[] before = existing.Describe(team?.Name);
            existing.Role = role;
            changes.Add(admin, MappingChange(before, existing.Describe(team?.Name)));
        }

        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        return await ReadAsync(admin, cancellationToken);
    }

    public async Task<TeamSourceSettings> UnmapGroupAsync(long mappingId, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.HoldOrganisationAsync(cancellationToken);
        GroupMapping mapping = await db.GroupMappings.Include(candidate => candidate.Team).SingleOrDefaultAsync(candidate => candidate.Id == mappingId, cancellationToken)
                               ?? throw new RefusedException(Refusal.UnknownGroupMapping);
        if (mapping.IsWorkspaceAdmin && await IsLastAdminGroupUnderProviderAsync(mapping.Id, cancellationToken))
            throw new RefusedException(Refusal.NoAdminGroupMapped);

        changes.Add(admin, MappingChange(mapping.Describe(mapping.Team?.Name), []));
        db.GroupMappings.Remove(mapping);
        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return await ReadAsync(admin, cancellationToken);
    }

    /// <summary>Whether the provider's groups are the Team source and no other group than <paramref name="mappingId" /> is mapped to workspace admin.</summary>
    private async Task<bool> IsLastAdminGroupUnderProviderAsync(long mappingId, CancellationToken cancellationToken) =>
        await db.ReadTeamSourceAsync(cancellationToken) == TeamSource.ProviderGroups
        && !await db.GroupMappings.AnyAsync(other => other.TeamId == null && other.Id != mappingId, cancellationToken);

    private static OrganisationSettingChange MappingChange(string[] from, string[] to) =>
        new() { Setting = OrganisationSetting.GroupMapping, From = from, To = to };

    /// <summary>Refuses the provider's groups as the source while no provider is connected or the connected one may not sign in <paramref name="admin" />, no group makes anyone a workspace admin or <paramref name="admin" /> is not known to be in one that does.</summary>
    private async Task RefuseUnlessReadyAsync(Person admin, TeamSource source, CancellationToken cancellationToken)
    {
        if (source != TeamSource.ProviderGroups)
            return;

        await db.HoldSignInProviderAsync(cancellationToken);
        SignInProvider provider = await FindProviderAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoSignInProvider);
        if (!provider.Allows(admin))
            throw new RefusedException(Refusal.OwnDomainNotAllowed);
        if (!await db.GroupMappings.AnyAsync(mapping => mapping.TeamId == null, cancellationToken))
            throw new RefusedException(Refusal.NoAdminGroupMapped);
        if (!await IsInAdminGroupAsync(admin, cancellationToken))
            throw new RefusedException(Refusal.NotInAdminGroup);
    }

    private Task<SignInProvider?> FindProviderAsync(CancellationToken cancellationToken) => db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken);

    /// <summary>Whether the last provider sign-in of <paramref name="person" /> brought a group that is mapped to workspace admin now.</summary>
    private Task<bool> IsInAdminGroupAsync(Person person, CancellationToken cancellationToken) =>
        db.LastProviderGroups.AnyAsync(last => last.PersonId == person.Id && db.GroupMappings.Any(mapping => mapping.TeamId == null && last.Groups.Contains(mapping.Group)), cancellationToken);

    private async Task<TeamSourceSettings> ReadAsync(Person admin, CancellationToken cancellationToken)
    {
        DateTimeOffset recentSince = clock.GetUtcNow() - SeenGroup.RECENT;
        List<MappedGroup> mappings = await db.GroupMappings.AsNoTracking()
            .Select(MappedGroup.FROM_MAPPING)
            .ToListAsync(cancellationToken);
        HashSet<string> mapped = mappings.Select(mapping => mapping.Group).ToHashSet(StringComparer.Ordinal);
        List<string> seen = await db.SeenGroups.AsNoTracking().Where(group => group.LastSeenAt >= recentSince).Select(group => group.Name).ToListAsync(cancellationToken);
        IQueryable<TeamMembership> active = db.TeamMemberships.OfActivePeople();
        List<MemberlessTeam> memberless = await db.Teams.AsNoTracking().InUse()
            .Where(team => !active.Any(membership => membership.TeamId == team.Id))
            .OrderBy(team => team.Name).ThenBy(team => team.Id)
            .Select(team => new MemberlessTeam(team.Id, team.Name))
            .ToListAsync(cancellationToken);
        SignInProvider? provider = await FindProviderAsync(cancellationToken);
        return new TeamSourceSettings(
            await db.ReadTeamSourceAsync(cancellationToken),
            provider is not null,
            mappings.OrderBy(mapping => mapping.Group, StringComparer.Ordinal).ThenBy(mapping => mapping.Id).ToList(),
            seen.Where(group => !mapped.Contains(group)).Order(StringComparer.Ordinal).ToList(),
            memberless,
            provider?.Allows(admin) == true,
            await IsInAdminGroupAsync(admin, cancellationToken));
    }
}
