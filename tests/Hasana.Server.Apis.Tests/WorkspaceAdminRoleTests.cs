using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Huda, the only workspace admin at first, makes Omar one and takes the role away.</summary>
public sealed class WorkspaceAdminRoleTests(PostgresContainer postgres) : OmarAccessTestsBase(postgres)
{
    [Fact]
    public async Task A_member_made_workspace_admin_manages_people_until_the_role_is_taken_away_and_both_are_listed()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => PeopleAs(Omar).ListAsync(Ct));

        await PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct);
        await PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct);

        Assert.True((await PeopleAs(Omar).ListAsync(Ct)).Single(person => person.Id == Omar.Id).IsWorkspaceAdmin);
        await PeopleAs(Huda).RemoveWorkspaceAdminAsync(Omar.Id, Ct);
        await PeopleAs(Huda).RemoveWorkspaceAdminAsync(Omar.Id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => PeopleAs(Omar).ListAsync(Ct));
        IReadOnlyList<SettingChange> changes = await ChangesAsync();
        Assert.Equal([["Omar Salem", "NotWorkspaceAdmin"], ["Omar Salem", "WorkspaceAdmin"]], changes.Select(change => change.To));
        Assert.All(changes, change => Assert.Equal((OrganisationSetting.WorkspaceAdmin, "Huda Al-Harbi", Server.Clock.GetUtcNow()), (change.Setting, change.ChangedBy, change.ChangedAt)));
    }

    [Fact]
    public async Task An_admin_gives_up_the_role_themselves_unless_no_other_active_admin_is_left()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.LastWorkspaceAdmin, () => PeopleAs(Huda).RemoveWorkspaceAdminAsync(Huda.Id, Ct));
        TestWorkspace.Member noor = await Workspace.AddAdminAsync("Noor Saleh");
        await PeopleAs(Huda).DeactivateAsync(noor.Id, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.LastWorkspaceAdmin, () => PeopleAs(Huda).RemoveWorkspaceAdminAsync(Huda.Id, Ct));
        await PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct);

        await PeopleAs(Huda).RemoveWorkspaceAdminAsync(Huda.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => PeopleAs(Huda).ListAsync(Ct));
        Assert.False((await PeopleAs(Omar).ListAsync(Ct)).Single(person => person.Id == Huda.Id).IsWorkspaceAdmin);
    }

    [Fact]
    public async Task Of_two_admins_who_give_up_the_role_at_once_one_keeps_it()
    {
        await PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct);

        (Refusal? First, Refusal? Second) outcome = await Server.InTurnAsync($"SELECT 1 FROM people WHERE id IN ({Huda.Id}, {Omar.Id}) FOR NO KEY UPDATE",
            (() => PeopleAs(Huda).RemoveWorkspaceAdminAsync(Huda.Id, Ct), () => PeopleAs(Omar).RemoveWorkspaceAdminAsync(Omar.Id, Ct)));

        Assert.Equal((null, Refusal.LastWorkspaceAdmin), outcome);
        Assert.Equal(1, await CountAdminsAsync());
    }

    [Fact]
    public async Task Of_two_admins_who_take_the_role_from_each_other_at_once_one_keeps_it()
    {
        await PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct);

        (Refusal? First, Refusal? Second) outcome = await Server.InTurnAsync($"SELECT 1 FROM people WHERE id IN ({Huda.Id}, {Omar.Id}) FOR NO KEY UPDATE",
            (() => PeopleAs(Huda).RemoveWorkspaceAdminAsync(Omar.Id, Ct), () => PeopleAs(Omar).RemoveWorkspaceAdminAsync(Huda.Id, Ct)));

        Assert.Null(outcome.First);
        Assert.NotNull(outcome.Second);
        Assert.Equal(1, await CountAdminsAsync());
    }

    [Theory]
    [InlineData(true, Refusal.NotWorkspaceAdmin)]
    [InlineData(false, Refusal.LastWorkspaceAdmin)]
    public async Task Giving_up_the_role_while_the_other_admin_is_deactivated_leaves_one_active_admin(bool isRoleFirst, Refusal refused)
    {
        await PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct);
        Func<Task> giveUp = () => PeopleAs(Huda).RemoveWorkspaceAdminAsync(Huda.Id, Ct);
        Func<Task> deactivate = () => PeopleAs(Huda).DeactivateAsync(Omar.Id, Ct);

        (Refusal? First, Refusal? Second) outcome = await Server.InTurnAsync($"SELECT 1 FROM people WHERE id IN ({Huda.Id}, {Omar.Id}) FOR NO KEY UPDATE",
            isRoleFirst ? (giveUp, deactivate) : (deactivate, giveUp));

        Assert.Equal((null, refused), outcome);
        Assert.Equal(1, await CountAdminsAsync());
    }

    [Fact]
    public async Task Someone_deactivated_yet_to_join_or_unknown_is_not_made_workspace_admin()
    {
        long invited = (await Workspace.SeedAsync(seeder =>
        {
            Person mona = seeder.Person("Mona Al-Saud");
            mona.PasswordHash = null;
            return mona;
        })).Id;
        await PeopleAs(Huda).DeactivateAsync(Omar.Id, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PersonDeactivated, () => PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PersonNotJoined, () => PeopleAs(Huda).MakeWorkspaceAdminAsync(invited, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => PeopleAs(Huda).MakeWorkspaceAdminAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task A_member_neither_gives_nor_takes_the_role()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => PeopleAs(Omar).MakeWorkspaceAdminAsync(Omar.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => PeopleAs(Omar).RemoveWorkspaceAdminAsync(Huda.Id, Ct));
    }

    [Fact]
    public async Task While_teams_come_from_the_providers_groups_nobody_changes_the_role_here()
    {
        await using (HasanaDbContext db = Workspace.OpenDatabase())
            await db.Organisations.ExecuteUpdateAsync(update => update.SetProperty(organisation => organisation.TeamSource, TeamSource.ProviderGroups), Ct);
        TestWorkspace.Member noor = await Workspace.AddAdminAsync("Noor Saleh");

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsFollowProvider, () => PeopleAs(Huda).MakeWorkspaceAdminAsync(Omar.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceAdminsFollowProvider, () => PeopleAs(Huda).RemoveWorkspaceAdminAsync(noor.Id, Ct));
    }

    [Fact]
    public async Task Deactivating_and_reactivating_someone_is_listed_once_each_with_who_did_it()
    {
        await PeopleAs(Huda).DeactivateAsync(Omar.Id, Ct);
        await PeopleAs(Huda).DeactivateAsync(Omar.Id, Ct);
        await PeopleAs(Huda).ReactivateAsync(Omar.Id, Ct);
        await PeopleAs(Huda).ReactivateAsync(Omar.Id, Ct);

        IReadOnlyList<SettingChange> changes = await ChangesAsync();
        Assert.Equal([["Omar Salem", "Active"], ["Omar Salem", "Deactivated"]], changes.Select(change => change.To));
        Assert.All(changes, change => Assert.Equal((OrganisationSetting.PersonStanding, "Huda Al-Harbi"), (change.Setting, change.ChangedBy)));
    }

    private async Task<int> CountAdminsAsync()
    {
        await using HasanaDbContext db = Workspace.OpenDatabase();
        return await db.People.CountAsync(person => person.IsWorkspaceAdmin && person.DeactivatedAt == null, Ct);
    }
}
