using Hasana.Application.Import;
using Hasana.Application.Refusals;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The crawl of an Asana faked at the edge, which answers with recorded replies, rate-limit replies among them.</summary>
public sealed class AsanaCrawlTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _second = null!;
    private TestWorkspace.Member _lead = null!;

    private FakeAsana Asana => _workspace.Server.Asana;

    private IAsanaImportService Import => Of(_workspace.Admin);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        long team = await _workspace.CreateTeamAsync("Art");
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (team, TeamRole.Lead));
        _second = await _workspace.AddPersonToAsync("Sara Nasser", (team, TeamRole.Member));
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        await db.People.Where(person => person.Id == _second.Id).ExecuteUpdateAsync(set => set.SetProperty(person => person.IsWorkspaceAdmin, true), Ct);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Only_a_workspace_admin_reaches_the_import()
    {
        IAsanaImportService import = Of(_lead);
        Func<Task>[] calls =
        [
            () => import.GetAsync(Ct),
            () => import.GetWorkspacesAsync(Ct),
            () => import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct),
            () => import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct),
            () => import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = 1 }, Ct),
            () => import.StartCrawlAsync(Ct),
            () => import.StopCrawlAsync(Ct),
            () => import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct),
        ];

        foreach (Func<Task> call in calls)
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, call);
    }

    [Fact]
    public async Task The_token_is_kept_encrypted_is_replaceable_and_only_its_last_characters_are_shown()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaTokenRefused, () => SaveAsync("not a token"));
        Assert.Null((await Import.GetAsync(Ct)).Token);

        AsanaImportView saved = await SaveAsync(FakeAsana.TOKEN);

        Assert.Equal(("dddd", _workspace.Server.Clock.GetUtcNow()), (saved.Token!.Ending, saved.Token.SavedAt));
        Assert.NotEmpty(saved.Token.SavedByName);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            Assert.DoesNotContain(FakeAsana.TOKEN, (await db.AsanaImports.SingleAsync(Ct)).Token);

        AsanaImportView replaced = await Of(_second).SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.SECOND_TOKEN }, Ct);
        Assert.Equal(("1111", "Sara Nasser"), (replaced.Token!.Ending, replaced.Token.SavedByName));
    }

    [Fact]
    public async Task A_saved_token_that_cannot_be_decrypted_is_refused_and_the_import_still_reads()
    {
        await ReadyAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.AsanaImports.ExecuteUpdateAsync(set => set.SetProperty(import => import.Token, "not-a-sealed-token"), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaTokenRefused, () => Import.GetWorkspacesAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaTokenRefused, ChooseAsync);
        Assert.Equal("dddd", (await Import.GetAsync(Ct)).Token!.Ending);
    }

    [Fact]
    public async Task A_token_sealed_under_another_key_or_cut_short_is_refused_not_thrown()
    {
        await ReadyAsync();
        string sealedToken;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            sealedToken = (await db.AsanaImports.SingleAsync(Ct)).Token;

        foreach (string unreadable in new[] { sealedToken[..^6] + (sealedToken[^6] == 'A' ? 'B' : 'A') + sealedToken[^5..], sealedToken[..^9] })
        {
            await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
                await db.AsanaImports.ExecuteUpdateAsync(set => set.SetProperty(import => import.Token, unreadable), Ct);

            await TestWorkspace.AssertRefusedAsync(Refusal.AsanaTokenRefused, () => Import.GetWorkspacesAsync(Ct));
        }
    }

    [Fact]
    public async Task A_workspace_list_Asana_gives_in_a_shape_Hasana_does_not_read_is_unreachable()
    {
        await ReadyAsync();
        Asana.Changed["workspaces"] = """{"data":[{"gid":"100"}]}""";

        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUnreachable, () => Import.GetWorkspacesAsync(Ct));
    }

    [Fact]
    public async Task A_token_Asana_refuses_after_it_was_saved_is_refused_when_the_workspaces_are_read()
    {
        await ReadyAsync();
        Asana.Tokens.TryRemove(FakeAsana.TOKEN, out _);

        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaTokenRefused, () => Import.GetWorkspacesAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaTokenRefused, ChooseAsync);
        Asana.Tokens[FakeAsana.TOKEN] = true;
    }

    [Fact]
    public async Task An_Asana_that_is_down_is_unreachable_when_the_workspaces_are_read()
    {
        await ReadyAsync();
        Asana.IsDown = true;

        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUnreachable, () => Import.GetWorkspacesAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUnreachable, ChooseAsync);
    }

    [Fact]
    public async Task An_Asana_that_never_answers_is_unreachable_after_a_short_wait()
    {
        await ReadyAsync();
        FakeAsana.Gate gate = Asana.Hold("workspaces");

        Task<IReadOnlyList<AsanaWorkspace>> reading = Import.GetWorkspacesAsync(Ct);
        await gate.Reached.Task.WaitAsync(TimeSpan.FromSeconds(30), Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(31));

        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaUnreachable, () => reading);
    }

    [Fact]
    public async Task A_workspace_the_token_no_longer_sees_is_not_listed_and_cannot_be_picked_again()
    {
        await ReadyAsync();
        Asana.Changed["workspaces"] = """{"data":[{"gid":"200","resource_type":"workspace","name":"Lina personal"}]}""";

        Assert.Equal(["Lina personal"], (await Import.GetWorkspacesAsync(Ct)).Select(workspace => workspace.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaWorkspaceUnseen, ChooseAsync);
        Assert.Equal("Alnoor", (await Import.GetAsync(Ct)).Workspace!.Name);
    }

    [Fact]
    public async Task Picking_a_workspace_lists_every_project_ticked_archived_ones_too()
    {
        await SaveAsync(FakeAsana.TOKEN);
        Assert.Equal(["Alnoor", "Lina personal"], (await Import.GetWorkspacesAsync(Ct)).Select(workspace => workspace.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaNotReady, () => Import.StartCrawlAsync(Ct));

        AsanaImportView chosen = await ChooseAsync();

        Assert.Equal("Alnoor", chosen.Workspace!.Name);
        Assert.Equal([("Old site", true, true), ("Spring release", false, true)], chosen.Projects.Select(project => (project.Name, project.IsArchived, project.IsIncluded)));
    }

    private IAsanaImportService Of(TestWorkspace.Member member) => _workspace.Server.Api<IAsanaImportService>(member.Browser);

    private Task<AsanaImportView> SaveAsync(string token) => Import.SaveTokenAsync(new AsanaTokenForm { Token = token }, Ct);

    private Task<AsanaImportView> ChooseAsync() => Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);

    private async Task ReadyAsync()
    {
        await SaveAsync(FakeAsana.TOKEN);
        await ChooseAsync();
    }
}
