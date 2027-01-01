using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Jobs;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Import;
using Hasana.Application.Jobs;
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
    public async Task A_crawl_whose_saved_token_cannot_be_decrypted_fails_with_the_token_refused()
    {
        await ReadyAsync();
        await HoldAtStoriesAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.AsanaImports.ExecuteUpdateAsync(set => set.SetProperty(import => import.Token, "not-a-sealed-token"), Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));

        AsanaImportView failed = await UntilAsync(CrawlState.Failed);

        Assert.Equal(CrawlProblem.TokenRefused, failed.Crawl.Problem);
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
            "files/3001/hero.png", "project.json", "sections.json", "shared/goals.json", "shared/portfolios.json", "shared/portfolios/4001/items.json",
            "shared/portfolios/4001/members.json", "shared/portfolios/4002/items.json", "shared/portfolios/4002/members.json",
            "shared/portfolios/4002/portfolio.json", "shared/project_templates/500.json", "shared/shared_portfolios.json", "shared/starred_portfolios.json", "shared/tags.json", "shared/teams.json", "shared/users.json",
            "shared/workspace_memberships.json", "status_updates.json", "task_templates.json", "tasks.json", "tasks/2001/attachments.json", "tasks/2001/dependents.json", "tasks/2001/stories.json", "tasks/2001/subtasks.json",
            "tasks/2002/attachments.json", "tasks/2002/dependencies.json", "tasks/2002/stories.json", "tasks/2003/attachments.json", "tasks/2003/stories.json",
        ], spring.Keys.Order(StringComparer.Ordinal));
        Assert.Equal("a picture", spring["files/3001/hero.png"]);
        Assert.Contains("docs.google.com/document/d/brief", spring["tasks/2001/attachments.json"]);
        Assert.Contains("\"completed_at\":\"2025-03-01T10:00:00.000Z\"", spring["tasks.json"]);
        Assert.Contains("\"likes\"", spring["tasks.json"]);
        Assert.Contains("\"dependency_type\":\"start_to_start\"", spring["tasks/2002/dependencies.json"]);
        Assert.Contains("\"dependency_type\":\"start_to_start\"", spring["tasks/2001/dependents.json"]);
        Assert.Equal("the plan", (await ZipAsync("Old site"))["files/3003/plan.pdf"]);
        Assert.Contains("\"access_level\":\"viewer\"", spring["shared/portfolios/4001/members.json"]);
        Assert.Contains("\"gid\":\"1002\"", spring["shared/portfolios/4002/items.json"]);
        Assert.Contains("\"status_type\":\"at_risk\"", spring["status_updates.json"]);
        Assert.Equal(0, Asana.TimesAsked("status_updates/4001"));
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
        Asana.Errors["projects/1001/tasks"] = HttpStatusCode.BadRequest;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView failed = await UntilAsync(CrawlState.Failed, TimeSpan.FromMinutes(30));

        Assert.Equal(CrawlProblem.AsanaUnreachable, failed.Crawl.Problem);
    }

    [Fact]
    public async Task A_workspace_without_teams_is_crawled_all_the_same()
    {
        await ReadyAsync();
        Asana.Errors["workspaces/100/teams"] = HttpStatusCode.BadRequest;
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
        Assert.All((await ZipAsync("Old site")).Keys, path => Assert.StartsWith("shared/", path));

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
        Assert.All((await ZipAsync("Spring release")).Keys, path => Assert.StartsWith("shared/", path));
        await UntilStoredAsync(count => count < all);

        AsanaImportView none = await Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);

        Assert.False(none.Crawl.HasData);
        await UntilStoredAsync(count => count == 0);
    }

    [Fact]
    public async Task Deleting_the_raw_crawl_of_one_project_reaches_another_admin_watching_the_import()
    {
        await CrawlAsync();
        long spring = await ProjectAsync("Spring release");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_second.Browser).WatchAsync(LiveItem.Import, signal.SignalAsync);
        await signal.DrainAsync();

        await Import.DeleteRawCrawlAsync(new RawCrawlDeletion { ProjectId = spring }, Ct);

        await signal.WaitAsync();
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

    [Fact]
    public async Task Deleting_the_last_projects_data_removes_the_data_every_project_uses()
    {
        await CrawlAsync();
        long spring = await ProjectAsync("Spring release");
        long old = await ProjectAsync("Old site");
        await Import.DeleteRawCrawlAsync(new RawCrawlDeletion { ProjectId = spring }, Ct);

        AsanaImportView none = await Import.DeleteRawCrawlAsync(new RawCrawlDeletion { ProjectId = old }, Ct);

        Assert.Equal((false, false, CrawlState.NotStarted), (none.Crawl.HasData, none.Crawl.HasSharedData, none.Crawl.State));
        Assert.Equal(HttpStatusCode.NotFound, await DownloadStatusAsync(_workspace.Admin, spring));
        await UntilStoredAsync(count => count == 0);
    }

    [Fact]
    public async Task Unticking_every_project_of_a_crawl_that_stored_none_removes_the_shared_data()
    {
        await ReadyAsync();
        Asana.Limit("projects/1001", TimeSpan.FromHours(1));
        Asana.Limit("projects/1002", TimeSpan.FromHours(1));
        await Import.StartCrawlAsync(Ct);
        await UntilHeldAsync();
        AsanaImportView stopped = await Import.StopCrawlAsync(Ct);
        Assert.True(stopped.Crawl.HasSharedData);

        await Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = stopped.Projects[0].Id, IsIncluded = false }, Ct);
        AsanaImportView none = await Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = stopped.Projects[1].Id, IsIncluded = false }, Ct);

        Assert.False(none.Crawl.HasData);
        await UntilStoredAsync(count => count == 0);
    }

    [Fact]
    public async Task What_Asana_does_not_share_is_counted_shown_and_told()
    {
        await ReadyAsync();
        Asana.Errors["projects/1002"] = HttpStatusCode.Forbidden;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(2, done.Crawl.RefusedItems);
        Assert.Equal("Old site", Assert.Single(done.Projects, project => project.IsUnavailable).Name);
        Assert.EndsWith(": 2", Assert.Single(await NoticesAsync(_workspace.Admin)).Text);
    }

    [Fact]
    public async Task A_file_whose_address_redirects_is_kept()
    {
        await ReadyAsync();
        Asana.Moved[FIRST_DOWNLOAD] = "/moved/3001";
        Asana.Moved["https://asanausercontent.example/moved/3001"] = "https://files.example/3001";
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(1, done.Crawl.RefusedItems);
        Assert.Equal("a picture", (await ZipAsync("Spring release"))["files/3001/hero.png"]);
    }

    [Theory]
    [InlineData("http://files.example/3001")]
    [InlineData("https://127.0.0.1/3001")]
    [InlineData("https://[fd00::1]/3001")]
    public async Task A_file_that_is_not_at_a_public_https_address_is_left_out_and_never_asked_for(string address)
    {
        await ReadyAsync();
        Asana.Changed["attachments/3001"] = $$$"""{"data":{"gid":"3001","download_url":"{{{address}}}"}}""";
        Asana.Moved["https://asanausercontent.example/files/3003?signature=def"] = address;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(3, done.Crawl.RefusedItems);
        Assert.Equal(0, Asana.TimesAsked(address));
        Assert.DoesNotContain("files/3001/hero.png", (await ZipAsync("Spring release")).Keys);
    }

    [Fact]
    public async Task A_file_whose_address_keeps_redirecting_is_left_out()
    {
        await ReadyAsync();
        Asana.Moved[FIRST_DOWNLOAD] = FIRST_DOWNLOAD;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(2, done.Crawl.RefusedItems);
        Assert.Equal(HostResolverExtensions.MAX_REDIRECTS + 1, Asana.TimesAsked(FIRST_DOWNLOAD));
    }

    [Fact]
    public async Task A_plan_without_portfolios_has_none()
    {
        await ReadyAsync();
        foreach (string list in new[] { "portfolios", "portfolio_memberships", "favorites" })
            Asana.Errors[$"workspaces/100/{list}"] = HttpStatusCode.PaymentRequired;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(1, done.Crawl.RefusedItems);
        Assert.Equal("[]", (await ZipAsync("Spring release"))["shared/portfolios.json"]);
        Assert.DoesNotContain(Asana.Asked, path => path.StartsWith("portfolios/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("portfolios", RawItemKind.Portfolios, HttpStatusCode.BadRequest)]
    [InlineData("portfolios", RawItemKind.Portfolios, HttpStatusCode.Forbidden)]
    [InlineData("portfolio_memberships", RawItemKind.SharedPortfolios, HttpStatusCode.BadRequest)]
    [InlineData("portfolio_memberships", RawItemKind.SharedPortfolios, HttpStatusCode.Forbidden)]
    [InlineData("favorites", RawItemKind.StarredPortfolios, HttpStatusCode.BadRequest)]
    [InlineData("favorites", RawItemKind.StarredPortfolios, HttpStatusCode.NotFound)]
    [InlineData("goals", RawItemKind.Goals, HttpStatusCode.BadRequest)]
    [InlineData("goals", RawItemKind.Goals, HttpStatusCode.Forbidden)]
    [InlineData("goals", RawItemKind.Goals, HttpStatusCode.NotFound)]
    public async Task A_refused_list_of_portfolios_or_goals_is_counted_and_named(string list, RawItemKind kind, HttpStatusCode answer)
    {
        await ReadyAsync();
        Asana.Errors[$"workspaces/100/{list}"] = answer;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(2, done.Crawl.RefusedItems);
        Assert.Equal([kind], done.Crawl.RefusedLists);
        Assert.DoesNotContain(kind switch
        {
            RawItemKind.SharedPortfolios => "shared/shared_portfolios.json",
            RawItemKind.StarredPortfolios => "shared/starred_portfolios.json",
            _ => $"shared/{list}.json",
        }, (await ZipAsync("Spring release")).Keys);
    }

    [Fact]
    public async Task A_nested_portfolio_Asana_does_not_share_is_counted()
    {
        await ReadyAsync();
        Asana.Errors["portfolios/4002/items"] = HttpStatusCode.Forbidden;
        await Import.StartCrawlAsync(Ct);

        AsanaImportView done = await UntilAsync(CrawlState.Finished);

        Assert.Equal(2, done.Crawl.RefusedItems);
        Assert.DoesNotContain("shared/portfolios/4002/items.json", (await ZipAsync("Spring release")).Keys);
    }

    [Fact]
    public async Task Portfolios_holding_each_other_are_each_read_once()
    {
        await ReadyAsync();
        Asana.Changed["portfolios/4002/items"] = """{"data":[{"gid":"4001","resource_type":"portfolio","name":"Launches"}]}""";
        Asana.Changed["portfolios/4001"] = """{"data":{"gid":"4001","resource_type":"portfolio","name":"Launches"}}""";
        await Import.StartCrawlAsync(Ct);

        await UntilAsync(CrawlState.Finished);

        foreach (string path in new[] { "portfolios/4001", "portfolios/4001/items", "portfolios/4002", "portfolios/4002/items" })
            Assert.Equal(1, Asana.TimesAsked(path));
    }

    [Fact]
    public async Task Crawling_again_after_a_finished_crawl_reads_the_portfolios_again()
    {
        await ReadyAsync();
        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);

        await Import.StartCrawlAsync(Ct);
        await UntilAsync(CrawlState.Finished);

        foreach (string path in new[] { "workspaces/100/portfolios", "portfolios/4001/items", "memberships/4001", "portfolios/4002", "portfolios/4002/items" })
            Assert.Equal(2, Asana.TimesAsked(path));
    }

    [Fact]
    public async Task A_rate_limit_half_way_through_a_list_goes_on_from_the_page_reached()
    {
        await ReadyAsync();
        const string tasks = "projects/1001/tasks";
        Asana.Changed[tasks] = """{"data":[{"gid":"2001","name":"First page","num_subtasks":0}],"next_page":{"offset":"second"}}""";
        Asana.Changed[$"{tasks}?offset=second"] = """{"data":[{"gid":"2002","name":"Second page","num_subtasks":0}]}""";
        Asana.Limit($"{tasks}?offset=second", TimeSpan.FromHours(1));
        await Import.StartCrawlAsync(Ct);
        await UntilHeldAsync();
        _workspace.Server.Clock.Advance(TimeSpan.FromHours(2));

        await UntilAsync(CrawlState.Finished);

        Assert.Equal(3, Asana.TimesAsked(tasks));
        string kept = (await ZipAsync("Spring release"))["tasks.json"];
        Assert.Contains("First page", kept);
        Assert.Contains("Second page", kept);
    }

    [Fact]
    public async Task A_crawl_that_cannot_store_anew_keeps_the_copy_it_had()
    {
        await CrawlAsync();
        Dictionary<string, string> before = await ZipAsync("Spring release");
        _workspace.Server.Files.IsFailingSaves = true;
        await Import.StartCrawlAsync(Ct);

        await UntilAsync(CrawlState.Failed, TimeSpan.FromMinutes(30));

        Assert.Equal(before, await ZipAsync("Spring release"));
    }

    [Fact]
    public async Task A_fetch_longer_than_the_lease_keeps_its_job()
    {
        await ReadyAsync();
        FakeAsana.Gate download = Asana.Hold(FIRST_DOWNLOAD);
        await Import.StartCrawlAsync(Ct);
        await UntilReachedAsync(download);

        for (int minute = 0; minute < 12; minute++)
            await TickAsync(TimeSpan.FromMinutes(1));

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            Assert.True((await SliceJobs(db).SingleAsync(Ct)).LeasedUntil > _workspace.Server.Clock.GetUtcNow());

        download.Opened.SetResult();
        await UntilAsync(CrawlState.Finished);
        Assert.Equal(1, Asana.TimesAsked(FIRST_DOWNLOAD));
    }

    [Fact]
    public async Task A_slice_that_runs_again_starts_no_second_chain()
    {
        await ReadyAsync();
        await HoldAtStoriesAsync();
        int asked = Asana.Asked.Count;
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Job waiting = await SliceJobs(db).AsNoTracking().SingleAsync(Ct);
        CrawlSlice next = JsonSerializer.Deserialize<CrawlSlice>(waiting.Payload, JsonSerializerOptions.Web)!;
        string earlier = JsonSerializer.Serialize(next with { Number = next.Number - 1 }, JsonSerializerOptions.Web);
        db.Jobs.Add(new Job { Type = waiting.Type, Payload = earlier, RunAt = _workspace.Server.Clock.GetUtcNow() });
        await db.SaveChangesAsync(Ct);

        for (int attempt = 0; attempt < 400 && await SliceJobs(db).CountAsync(Ct) > 1; attempt++)
            await TickAsync(TimeSpan.FromSeconds(1));

        Assert.Equal(1, await SliceJobs(db).CountAsync(Ct));
        Assert.Equal(asked, Asana.Asked.Count);
    }

    [Fact]
    public async Task A_crawl_stopped_during_a_fetch_keeps_that_item_and_asks_for_no_more()
    {
        await ReadyAsync();
        FakeAsana.Gate stories = Asana.Hold(STORIES);
        await Import.StartCrawlAsync(Ct);
        await UntilReachedAsync(stories);

        await Import.StopCrawlAsync(Ct);
        int asked = Asana.Asked.Count;
        stories.Opened.SetResult();
        await UntilNoSliceAsync();

        Assert.Equal(asked, Asana.Asked.Count);
        Assert.Equal(CrawlState.Stopped, (await Import.GetAsync(Ct)).Crawl.State);
        Assert.Contains("tasks/2001/stories.json", (await ZipAsync("Spring release")).Keys);
    }

    [Fact]
    public async Task A_project_unticked_while_the_crawl_runs_is_not_read_further()
    {
        await ReadyAsync();
        long old = await ProjectAsync("Old site");
        FakeAsana.Gate sections = Asana.Hold("projects/1001/sections");
        await Import.StartCrawlAsync(Ct);
        await UntilReachedAsync(sections);

        await Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = old, IsIncluded = false }, Ct);
        sections.Opened.SetResult();
        await UntilAsync(CrawlState.Finished);

        Assert.Equal(0, Asana.TimesAsked("projects/1002/tasks"));
        Assert.True((await Import.GetAsync(Ct)).Crawl.HasSharedData);
    }

    [Fact]
    public async Task Data_deleted_while_a_stopped_crawl_still_fetches_leaves_nothing_behind()
    {
        await ReadyAsync();
        FakeAsana.Gate download = Asana.Hold(FIRST_DOWNLOAD);
        await Import.StartCrawlAsync(Ct);
        await UntilReachedAsync(download);

        await TestWorkspace.AssertRefusedAsync(Refusal.CrawlRunning, () => Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct));
        await Import.StopCrawlAsync(Ct);
        await Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);
        download.Opened.SetResult();
        await UntilNoSliceAsync();

        await UntilStoredAsync(count => count == 0);
        Assert.False((await Import.GetAsync(Ct)).Crawl.HasData);
    }

    [Fact]
    public async Task Data_deleted_while_a_list_is_part_read_leaves_no_pages_behind()
    {
        await ReadyAsync();
        const string tasks = "projects/1001/tasks";
        Asana.Changed[tasks] = """{"data":[{"gid":"2001","num_subtasks":0}],"next_page":{"offset":"second"}}""";
        Asana.Limit($"{tasks}?offset=second", TimeSpan.FromHours(1));
        FakeAsana.Gate second = Asana.Hold("offset=second");
        await Import.StartCrawlAsync(Ct);
        await UntilReachedAsync(second);

        await Import.StopCrawlAsync(Ct);
        await Import.DeleteRawCrawlAsync(new RawCrawlDeletion(), Ct);
        second.Opened.SetResult();
        await UntilNoSliceAsync();

        await UntilStoredAsync(count => count == 0);
    }

    [Fact]
    public async Task Unticking_every_project_while_the_crawl_runs_leaves_no_shared_data()
    {
        await ReadyAsync();
        IReadOnlyList<AsanaProjectView> projects = (await Import.GetAsync(Ct)).Projects;
        FakeAsana.Gate tags = Asana.Hold("workspaces/100/tags");
        await Import.StartCrawlAsync(Ct);
        await UntilReachedAsync(tags);

        foreach (AsanaProjectView project in projects)
            await Import.IncludeProjectAsync(new AsanaProjectChoice { ProjectId = project.Id, IsIncluded = false }, Ct);
        tags.Opened.SetResult();
        await UntilAsync(CrawlState.Finished);

        AsanaImportView view = await Import.GetAsync(Ct);
        Assert.False(view.Crawl.HasSharedData);
    }

    private static IQueryable<Job> SliceJobs(HasanaDbContext db) => db.Jobs.Where(job => job.Type == JobRunner<CrawlSlice>.Type);

    private async Task UntilReachedAsync(FakeAsana.Gate gate)
    {
        for (int attempt = 0; attempt < 400 && !gate.Reached.Task.IsCompleted; attempt++)
            await TickAsync(TimeSpan.FromSeconds(1));

        Assert.True(gate.Reached.Task.IsCompleted, "Asana was never asked for what is held.");
    }

    private async Task UntilNoSliceAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        for (int attempt = 0; attempt < 400 && await SliceJobs(db).AnyAsync(Ct); attempt++)
            await TickAsync(TimeSpan.FromSeconds(1));

        Assert.False(await SliceJobs(db).AnyAsync(Ct));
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
        using DueJobs jobs = new(_workspace.Server, JobRunner<CrawlSlice>.Type);
        for (int attempt = 0; attempt < 400; attempt++)
        {
            AsanaImportView view = await Import.GetAsync(Ct);
            if (isReached(view))
                return view;

            if (!await jobs.TryRunNextAsync())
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
