using System.IO.Compression;
using System.Net;
using System.Text;
using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The crawl of an Asana faked at the edge, which answers with recorded replies, rate-limit replies among them.</summary>
public sealed class AsanaCrawlTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string STORIES = "tasks/2001/stories";
    private const string FIRST_DOWNLOAD = "https://asanausercontent.example/files/3001?signature=abc";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _second = null!;
    private TestWorkspace.Member _lead = null!;

    private FakeAsana Asana => _workspace.Server.Asana;

    private IAsanaImportService Import => Of(_workspace.Admin);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, _ => { });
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
    public async Task Picking_a_workspace_lists_every_project_ticked_archived_ones_too()
    {
        await SaveAsync(FakeAsana.TOKEN);
        Assert.Equal(["Alnoor", "Lina personal"], (await Import.GetWorkspacesAsync(Ct)).Select(workspace => workspace.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaNotReady, () => Import.StartCrawlAsync(Ct));

        AsanaImportView chosen = await ChooseAsync();

        Assert.Equal("Alnoor", chosen.Workspace!.Name);
        Assert.Equal([("Old site", true, true), ("Spring release", false, true)], chosen.Projects.Select(project => (project.Name, project.IsArchived, project.IsIncluded)));
    }

    [Fact]
    public async Task The_crawl_keeps_every_item_and_file_in_the_raw_crawl_area_and_tells_every_admin()
    {
        await ReadyAsync();
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal((0, true), (done.Crawl.WaitingItems, done.Crawl.HasData));
        Assert.All(_workspace.Server.Files.Keys, key => Assert.StartsWith("crawl/", key));
        Dictionary<string, string> spring = await ZipAsync("Spring release");
        Assert.Equal(
        [
            "files/3001/hero.png", "project.json", "sections.json", "shared/projects.json", "shared/tags.json", "shared/teams.json", "shared/users.json",
            "shared/workspace_memberships.json", "tasks.json", "tasks/2001/attachments.json", "tasks/2001/stories.json", "tasks/2001/subtasks.json",
            "tasks/2002/attachments.json", "tasks/2002/stories.json", "tasks/2003/attachments.json", "tasks/2003/stories.json",
        ], spring.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("a picture", spring["files/3001/hero.png"]);
        Assert.Contains("docs.google.com/document/d/brief", spring["tasks/2001/attachments.json"]);
        Assert.Contains("\"completed_at\":\"2025-03-01T10:00:00.000Z\"", spring["tasks.json"]);
        Assert.Contains("\"likes\"", spring["tasks.json"]);
        Assert.Equal("the plan", (await ZipAsync("Old site"))["files/3003/plan.pdf"]);
        foreach (TestWorkspace.Member admin in new[] { _workspace.Admin, _second })
            Assert.Equal(NoticeKind.CrawlFinished, Assert.Single(await NoticesAsync(admin)).Kind);
        Assert.Empty(await NoticesAsync(_lead));
    }

    [Fact]
    public async Task A_rate_limit_reply_holds_the_crawl_for_as_long_as_Asana_asks()
    {
        await ReadyAsync();
        Asana.Limit(STORIES, TimeSpan.FromHours(1));
        await Import.StartCrawlAsync(Ct);
        AsanaImportView held = await UntilHeldAsync();
        int asked = Asana.Asked.Count;

        await TickAsync(TimeSpan.FromMinutes(50));

        Assert.Equal(asked, Asana.Asked.Count);
        Assert.Equal(CrawlState.Running, held.Crawl.State);
        Assert.NotNull(held.Crawl.MinutesLeft);
        Assert.True(held.Crawl.WaitingItems > 0);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(11));
        await UntilAsync(CrawlState.Finished);
        Assert.Equal(2, Asana.TimesAsked(STORIES));
    }

    [Fact]
    public async Task A_stopped_crawl_resumes_without_asking_again_for_what_is_stored()
    {
        await ReadyAsync();
        await HoldAtStoriesAsync();
        await TestWorkspace.AssertRefusedAsync(Refusal.CrawlRunning, () => Of(_second).StartCrawlAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.CrawlRunning, () => Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct));

        AsanaImportView stopped = await Of(_second).StopCrawlAsync(Ct);
        Assert.Equal(CrawlState.Stopped, stopped.Crawl.State);
        Assert.Empty(await NoticesAsync(_workspace.Admin));

        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);
        Assert.Equal(1, Asana.TimesAsked("projects/1001/tasks"));
        Assert.Equal(1, Asana.TimesAsked("workspaces/100/users"));
    }

    [Fact]
    public async Task A_new_token_saved_while_the_crawl_runs_carries_it_on()
    {
        await ReadyAsync();
        await HoldAtStoriesAsync();

        await SaveAsync(FakeAsana.SECOND_TOKEN);
        Asana.Tokens.TryRemove(FakeAsana.TOKEN, out _);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));

        await UntilAsync(CrawlState.Finished);
        Assert.Equal(FakeAsana.SECOND_TOKEN, Asana.Used.Last());
    }

    [Fact]
    public async Task A_refused_token_fails_the_crawl_and_every_admin_is_told()
    {
        await ReadyAsync();
        await HoldAtStoriesAsync();
        Asana.Tokens.Clear();
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));

        AsanaImportView failed = await UntilAsync(CrawlState.Failed);

        Assert.Equal(CrawlProblem.TokenRefused, failed.Crawl.Problem);
        Assert.Equal(NoticeKind.CrawlFailed, Assert.Single(await NoticesAsync(_second)).Kind);
    }

    [Fact]
    public async Task An_Asana_that_keeps_not_answering_fails_the_crawl()
    {
        await ReadyAsync();
        Asana.IsDown = true;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView failed = await UntilAsync(CrawlState.Failed, TimeSpan.FromMinutes(30));

        Assert.Equal(CrawlProblem.AsanaUnreachable, failed.Crawl.Problem);
    }

    [Fact]
    public async Task A_list_Asana_rejects_fails_the_crawl_instead_of_leaving_it_out()
    {
        await ReadyAsync();
        Asana.Rejected["projects/1001/tasks"] = true;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView failed = await UntilAsync(CrawlState.Failed, TimeSpan.FromMinutes(30));

        Assert.Equal(CrawlProblem.AsanaUnreachable, failed.Crawl.Problem);
    }

    [Fact]
    public async Task A_workspace_without_teams_is_crawled_all_the_same()
    {
        await ReadyAsync();
        Asana.Rejected["workspaces/100/teams"] = true;
        await Import.StartCrawlAsync(Ct);

        await UntilAsync(CrawlState.Finished);
    }

    [Fact]
    public async Task An_unticked_project_is_left_out_and_can_be_crawled_later()
    {
        await ReadyAsync();
        long old = await ProjectAsync("Old site");
        await Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = old, IsIncluded = false }, Ct);
        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);
        Assert.Equal(0, Asana.TimesAsked("projects/1002"));
        Assert.Equal(HttpStatusCode.NotFound, await DownloadStatusAsync(_workspace.Admin, old));

        await Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = old, IsIncluded = true }, Ct);
        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);

        Assert.Contains("files/3003/plan.pdf", (await ZipAsync("Old site")).Keys);
    }

    [Fact]
    public async Task A_new_crawl_reads_Asana_afresh_reuses_the_files_held_and_drops_what_is_gone()
    {
        await CrawlAsync();
        Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the new hero","num_subtasks":0}]}""";

        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);

        Assert.Equal(1, Asana.TimesAsked(FIRST_DOWNLOAD));
        Dictionary<string, string> spring = await ZipAsync("Spring release");
        Assert.Contains("Build the new hero", spring["tasks.json"]);
        Assert.Equal("a picture", spring["files/3001/hero.png"]);
        Assert.DoesNotContain("tasks/2002/stories.json", spring.Keys);
        Assert.DoesNotContain("tasks/2001/subtasks.json", spring.Keys);
    }

    [Fact]
    public async Task An_admin_deletes_the_raw_crawl_of_one_project_or_all_of_it()
    {
        await CrawlAsync();
        int all = _workspace.Server.Files.Keys.Count;
        long spring = await ProjectAsync("Spring release");

        AsanaImportView one = await Import.DeleteRawCrawlAsync(new RawCrawlDeletion { ProjectId = spring }, Ct);

        Assert.Equal((0, true), (one.Projects.Single(project => project.Id == spring).StoredItems, one.Crawl.HasData));
        Assert.Equal(HttpStatusCode.NotFound, await DownloadStatusAsync(_workspace.Admin, spring));
        await UntilStoredAsync(count => count < all);

        AsanaImportView none = await Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);

        Assert.False(none.Crawl.HasData);
        await UntilStoredAsync(count => count == 0);
    }

    [Fact]
    public async Task Only_a_workspace_admin_downloads_the_raw_crawl()
    {
        await CrawlAsync();
        long spring = await ProjectAsync("Spring release");

        Assert.Equal(HttpStatusCode.Forbidden, await DownloadStatusAsync(_lead, spring));
        Assert.Equal(HttpStatusCode.OK, await DownloadStatusAsync(_second, spring));
    }

    [Fact]
    public async Task Another_workspace_cannot_be_picked_while_data_of_this_one_is_kept()
    {
        await CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.RawCrawlHeld, () => Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "200" }, Ct));
    }

    [Fact]
    public async Task A_token_that_cannot_see_the_workspace_is_refused_only_while_its_data_is_kept()
    {
        await ReadyAsync();
        Asana.Changed["workspaces"] = """{"data":[{"gid":"200","name":"Lina personal"}]}""";
        Assert.Null((await SaveAsync(FakeAsana.SECOND_TOKEN)).Workspace);

        Asana.Changed.Clear();
        await CrawlAsync();
        Asana.Changed["workspaces"] = """{"data":[{"gid":"200","name":"Lina personal"}]}""";

        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaWorkspaceUnseen, () => SaveAsync(FakeAsana.SECOND_TOKEN));
    }

    private IAsanaImportService Of(TestWorkspace.Member member) => _workspace.Server.Api<IAsanaImportService>(member.Browser);

    private Task<AsanaImportView> SaveAsync(string token) => Import.SaveTokenAsync(new AsanaTokenForm { Token = token }, Ct);

    private Task<AsanaImportView> ChooseAsync() => Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);

    private async Task ReadyAsync()
    {
        await SaveAsync(FakeAsana.TOKEN);
        await ChooseAsync();
    }

    private async Task CrawlAsync()
    {
        await ReadyAsync();
        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);
    }

    /// <summary>Starts a crawl that a rate-limit reply holds for an hour half way through.</summary>
    private async Task HoldAtStoriesAsync()
    {
        Asana.Limit(STORIES, TimeSpan.FromHours(1));
        await Import.StartCrawlAsync(Ct);
        await UntilHeldAsync();
    }

    private async Task<long> ProjectAsync(string name) => (await Import.GetAsync(Ct)).Projects.Single(project => project.Name == name).Id;

    private async Task TickAsync(TimeSpan passes)
    {
        _workspace.Server.Clock.Advance(passes);
        await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
    }

    private async Task<AsanaImportView> UntilAsync(Func<AsanaImportView, bool> isReached, TimeSpan step)
    {
        for (int attempt = 0; attempt < 400; attempt++)
        {
            AsanaImportView view = await Import.GetAsync(Ct);
            if (isReached(view))
                return view;

            await TickAsync(step);
        }

        Assert.Fail("The crawl did not get there.");
        return null!;
    }

    private Task<AsanaImportView> UntilAsync(CrawlState state, TimeSpan? step = null) => UntilAsync(view => view.Crawl.State == state, step ?? TimeSpan.FromSeconds(1));

    private Task<AsanaImportView> UntilHeldAsync() => UntilAsync(view => view.Crawl.WaitsUntil is not null, TimeSpan.FromSeconds(1));

    private async Task UntilStoredAsync(Func<int, bool> isReached)
    {
        for (int attempt = 0; attempt < 400 && !isReached(_workspace.Server.Files.Keys.Count); attempt++)
            await TickAsync(TimeSpan.FromSeconds(1));

        Assert.True(isReached(_workspace.Server.Files.Keys.Count));
    }

    private async Task<IReadOnlyList<InboxItemView>> NoticesAsync(TestWorkspace.Member member) =>
        (await _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct))
        .Where(item => item.Kind is NoticeKind.CrawlFinished or NoticeKind.CrawlFailed).ToList();

    private Task<HttpResponseMessage> DownloadAsync(TestWorkspace.Member member, long projectId) =>
        _workspace.Server.CreateDefaultClient(new CookieContainerHandler(member.Browser)).GetAsync(RawCrawlRoutes.PathOf(projectId), Ct);

    private async Task<HttpStatusCode> DownloadStatusAsync(TestWorkspace.Member member, long projectId)
    {
        using HttpResponseMessage response = await DownloadAsync(member, projectId);
        return response.StatusCode;
    }

    private async Task<Dictionary<string, string>> ZipAsync(string project)
    {
        using HttpResponseMessage response = await DownloadAsync(_workspace.Admin, await ProjectAsync(project));
        response.EnsureSuccessStatusCode();
        using ZipArchive zip = new(new MemoryStream(await response.Content.ReadAsByteArrayAsync(Ct)), ZipArchiveMode.Read);
        Dictionary<string, string> entries = new();
        foreach (ZipArchiveEntry entry in zip.Entries)
        {
            using StreamReader reader = new(entry.Open(), Encoding.UTF8);
            entries[entry.FullName] = await reader.ReadToEndAsync(Ct);
        }

        return entries;
    }
}
