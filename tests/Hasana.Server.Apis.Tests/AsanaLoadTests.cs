using System.Text.Json.Nodes;
using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Attachments;
using Hasana.Domain.Inbox;
using Hasana.Domain.Import;
using Hasana.Domain.People;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The load of the Raw crawl into Hasana: a trial that can be removed and the one bulk import.</summary>
public sealed class AsanaLoadTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lead = null!;

    public async ValueTask InitializeAsync() => (_workspace, _crawl, _lead) = await AsanaCrawlDriver.StartWithArtTeamAsync(postgres);

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Only_a_workspace_admin_loads_stops_or_removes()
    {
        IImportLoadService lead = _workspace.Server.Api<IImportLoadService>(_lead.Browser);
        Func<Task>[] calls =
        [
            () => lead.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [1] }, Ct),
            () => lead.StopAsync(Ct),
            () => lead.RemoveTrialAsync(Ct),
        ];

        foreach (Func<Task> call in calls)
            await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, call);
    }

    [Fact]
    public async Task A_load_waits_for_a_finished_crawl()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.AsanaNotReady, () => _crawl.Load.StartAsync(Trial(1), Ct));
        await _crawl.Import.SaveTokenAsync(new AsanaTokenForm { Token = FakeAsana.TOKEN }, Ct);
        await _crawl.Import.ChooseWorkspaceAsync(new AsanaWorkspaceChoice { Gid = "100" }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.CrawlNotFinished, () => _crawl.Load.StartAsync(Trial(1), Ct));
    }

    [Fact]
    public async Task A_trial_brings_in_the_tasks_with_their_Asana_times_and_one_import_entry()
    {
        await _crawl.CrawlAsync();
        long project = await ProjectIdAsync("Spring release");

        await _crawl.Load.StartAsync(Trial(project), Ct);
        AsanaImportView view = await _crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Finished, view.Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<TaskItem> tasks = await db.Tasks.Where(task => task.ImportLoadId != null).ToListAsync(Ct);
        Assert.Equal(["2001", "2002", "2003"], tasks.Select(task => task.AsanaGid).Order());
        TaskItem hero = tasks.Single(task => task.AsanaGid == "2001");
        Assert.Equal(new DateTimeOffset(2025, 3, 1, 10, 0, 0, TimeSpan.Zero), hero.ClosedAt);
        Assert.Equal(WorkStatus.Done, hero.Status);
        Assert.Null(hero.RequesterId);
        Assert.Equal(1, await db.TaskActivities.CountAsync(activity => activity.TaskId == hero.Id, Ct));
        Assert.Equal(ActivityKind.ImportedFromAsana, (await db.TaskActivities.SingleAsync(activity => activity.TaskId == hero.Id, Ct)).Kind);
        Assert.Equal(1, await db.TaskLikes.CountAsync(Ct));
        Assert.Equal("Looks good", (await db.Comments.SingleAsync(Ct)).Body);
    }

    [Fact]
    public async Task Asana_files_are_copied_and_the_others_become_links()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<Attachment> attachments = await db.Attachments.ToListAsync(Ct);
        Assert.Single(attachments, attachment => attachment.Url == "https://docs.google.com/document/d/brief");
        Assert.Single(attachments, attachment => attachment.StorageKey != null);
    }

    [Fact]
    public async Task Copied_files_are_queued_for_the_malware_scan_with_the_rows_that_hold_them()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        for (int attempt = 0; attempt < 400; attempt++)
        {
            await using HasanaDbContext db = _workspace.Server.OpenDatabase();
            if ((await db.Attachments.SingleAsync(attachment => attachment.StorageKey != null, Ct)).Scan == ScanState.Ready)
                return;

            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Delay(TimeSpan.FromMilliseconds(25), TimeProvider.System, Ct);
        }

        Assert.Fail("The copied file was never scanned.");
    }

    [Fact]
    public async Task People_are_created_without_notices_and_the_admins_get_one_notice()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(1, await db.People.CountAsync(person => person.Email == "lina@example.com", Ct));
        IReadOnlyList<InboxItemView> notices = await _workspace.Server.Api<IInboxService>(_workspace.Admin.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Single(notices, item => item.Kind == NoticeKind.ImportFinished);
        Assert.DoesNotContain(notices, item => item.Kind is NoticeKind.Assigned or NoticeKind.MentionedYou);
    }

    [Fact]
    public async Task Removing_the_trial_reaches_the_import_the_lists_and_the_projects_it_added()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();
        long project;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            project = await db.Projects.Where(added => added.ImportLoadId != null).Select(added => added.Id).SingleAsync(Ct);

        IChangeFeed feed = _workspace.Server.ChangeFeed(_workspace.Admin.Browser);
        ChangeSignal onImport = new();
        ChangeSignal onList = new();
        ChangeSignal onPortfolios = new();
        ChangeSignal onProject = new();
        await using IAsyncDisposable importWatch = await feed.WatchAsync(LiveItem.Import, onImport.SignalAsync);
        await using IAsyncDisposable listWatch = await feed.WatchAsync(LiveItem.ProjectList, onList.SignalAsync);
        await using IAsyncDisposable portfoliosWatch = await feed.WatchAsync(LiveItem.PortfolioList, onPortfolios.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, project), onProject.SignalAsync);
        await onImport.DrainAsync();
        await onList.DrainAsync();
        await onPortfolios.DrainAsync();
        await onProject.DrainAsync();

        await _crawl.Load.RemoveTrialAsync(Ct);

        await onImport.WaitAsync();
        await onList.WaitAsync();
        await onPortfolios.WaitAsync();
        await onProject.WaitAsync();
    }

    [Fact]
    public async Task Removing_the_trial_reaches_the_team_the_assignee_and_the_reviewer_of_its_tasks()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();
        long team = await TeamIdAsync();
        TestWorkspace.Member assignee = await _workspace.AddPersonToAsync("Aya", (team, TeamRole.Member));
        TestWorkspace.Member reviewer = await _workspace.AddPersonToAsync("Rami", (team, TeamRole.Member));
        long task;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            task = await db.Tasks.Where(added => added.ImportLoadId != null && added.ParentId == null && added.ClosedAt == null).Select(added => added.Id).FirstAsync(Ct);

        await _lead.AssignTeamAsync(task, team);
        await _lead.AcceptAsync(task, assignee.Id);
        await _lead.RequestApprovalAsync(task, reviewer);

        ChangeSignal[] signals = [new(), new(), new(), new(), new()];
        await using IAsyncDisposable intakeWatch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Intake, team), signals[0].SignalAsync);
        await using IAsyncDisposable workloadWatch = await _workspace.Server.ChangeFeed(_lead.Browser).WatchAsync(new LiveItem(LiveItemKind.Workload, team), signals[1].SignalAsync);
        await using IAsyncDisposable assigneeWatch = await _workspace.Server.ChangeFeed(assignee.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, assignee.Id), signals[2].SignalAsync);
        await using IAsyncDisposable reviewerWatch = await _workspace.Server.ChangeFeed(reviewer.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, reviewer.Id), signals[3].SignalAsync);
        await using IAsyncDisposable inboxWatch = await _workspace.Server.ChangeFeed(reviewer.Browser).WatchAsync(new LiveItem(LiveItemKind.Inbox, reviewer.Id), signals[4].SignalAsync);
        foreach (ChangeSignal signal in signals)
            await signal.DrainAsync();

        await _crawl.Load.RemoveTrialAsync(Ct);

        foreach (ChangeSignal signal in signals)
            await signal.WaitAsync();
    }

    [Fact]
    public async Task Removing_the_trial_removes_what_it_added_and_leaves_the_people()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();
        int people;
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            people = await db.People.CountAsync(Ct);

        await _crawl.Load.RemoveTrialAsync(Ct);

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            Assert.Equal(0, await db.Tasks.CountAsync(task => task.ImportLoadId != null, Ct));
            Assert.Equal(0, await db.Comments.CountAsync(Ct));
            Assert.Equal(0, await db.Attachments.CountAsync(Ct));
            Assert.Equal(people, await db.People.CountAsync(Ct));
        }

        Assert.Null((await _crawl.Import.GetAsync(Ct)).Load);
        await TestWorkspace.AssertRefusedAsync(Refusal.NoTrial, () => _crawl.Load.RemoveTrialAsync(Ct));
    }

    [Fact]
    public async Task Only_one_trial_stands_and_a_bulk_import_waits_for_it_to_go()
    {
        await _crawl.CrawlAsync();
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.TrialLoaded, async () => await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Old site")), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.TrialLoaded, () => _crawl.Load.StartAsync(Bulk(), Ct));

        await _crawl.Load.RemoveTrialAsync(Ct);
        await _crawl.Load.StartAsync(Bulk(), Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);
    }

    [Fact]
    public async Task A_bulk_import_refuses_a_workspace_with_tasks_but_not_one_with_only_deleted_tasks()
    {
        await _crawl.CrawlAsync();
        long project = await _lead.CreateProjectAsync("Native", await TeamIdAsync());
        long task = await _lead.QuickAddAsync(project, "Existing");

        await TestWorkspace.AssertRefusedAsync(Refusal.WorkspaceHasTasks, () => _crawl.Load.StartAsync(Bulk(), Ct));

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.Tasks.Where(item => item.Id == task).ExecuteUpdateAsync(set => set.SetProperty(item => item.DeletedAt, _workspace.Server.Clock.GetUtcNow()), Ct);

        await _crawl.Load.StartAsync(Bulk(), Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);
    }

    [Fact]
    public async Task A_project_with_no_team_refuses_the_load()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1004", "Loose", null));
        await _crawl.CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.ImportProjectsHaveNoTeam, () => _crawl.Load.StartAsync(Bulk(), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ImportProjectsHaveNoTeam, async () => await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Loose")), Ct));
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
    }

    [Fact]
    public async Task A_trial_needs_projects_that_were_crawled()
    {
        await _crawl.CrawlAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.NoImportProjects, () => _crawl.Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [] }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownAsanaProject, () => _crawl.Load.StartAsync(Trial(999_999), Ct));
    }

    [Fact]
    public async Task A_failed_load_removes_everything_it_added_and_tells_the_admins()
    {
        await _crawl.CrawlAsync();
        _workspace.Server.Files.IsFailing = true;
        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);

        AsanaImportView view = await _crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Failed, view.Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(0, await db.Tasks.CountAsync(task => task.ImportLoadId != null, Ct));
        IReadOnlyList<InboxItemView> notices = await _workspace.Server.Api<IInboxService>(_workspace.Admin.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Single(notices, item => item.Kind == NoticeKind.ImportFailed);
    }

    [Fact]
    public async Task Stopping_a_running_load_removes_what_it_added()
    {
        await _crawl.CrawlAsync();
        _workspace.Server.Files.IsSilent = true;
        await _crawl.Load.StartAsync(Bulk(), Ct);

        await _crawl.Load.StopAsync(Ct);

        Assert.Equal(ImportLoadState.Stopped, (await _crawl.Import.GetAsync(Ct)).Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(0, await db.Tasks.CountAsync(task => task.ImportLoadId != null, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NoTrial, () => _crawl.Load.RemoveTrialAsync(Ct));
    }

    [Fact]
    public async Task A_tag_is_made_once_per_name_with_its_colour_and_joins_the_list_of_each_project_that_uses_it()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        _crawl.Asana.Changed["workspaces/100/tags"] = """{"data":[{"gid":"700","name":"urgent","color":"dark-red"},{"gid":"701","name":"Urgent","color":"dark-blue"}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the hero","tags":[{"gid":"701","name":"Urgent"}],"num_subtasks":0}]}""";
        _crawl.Asana.Changed["projects/1002/tasks"] = """{"data":[{"gid":"2004","name":"Archive","tags":[{"gid":"700","name":"urgent"}],"num_subtasks":0}]}""";
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Bulk(), Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Tag tag = await db.Tags.SingleAsync(Ct);
        Assert.Equal("urgent", tag.Name, ignoreCase: true);
        Assert.Equal(TagColour.Red, tag.Colour);
        Assert.Equal(2, await db.ProjectTags.CountAsync(listing => listing.TagId == tag.Id, Ct));
        Assert.Equal(2, await db.TaskTags.CountAsync(link => link.TagId == tag.Id, Ct));
    }

    [Fact]
    public async Task Each_colour_a_workspace_answers_becomes_the_nearest_one_and_none_takes_the_least_used()
    {
        await AssertTagColoursAsync(
            ("red", TagColour.Red),
            ("orange", TagColour.Orange),
            ("yellow-orange", TagColour.Orange),
            ("yellow", TagColour.Yellow),
            ("yellow-green", TagColour.Yellow),
            ("green", TagColour.Green),
            ("blue-green", TagColour.Teal),
            ("aqua", TagColour.Cyan),
            ("none", TagColour.Blue),
            ("blue", TagColour.Blue),
            ("purple", TagColour.Purple),
            ("indigo", TagColour.Purple),
            ("magenta", TagColour.Red),
            ("hot-pink", TagColour.Red),
            ("pink", TagColour.Red),
            ("cool-gray", TagColour.Cyan));
    }

    [Fact]
    public async Task Each_dark_or_light_colour_becomes_the_nearest_one()
    {
        await AssertTagColoursAsync(
            ("dark-pink", TagColour.Red),
            ("dark-red", TagColour.Red),
            ("dark-orange", TagColour.Orange),
            ("dark-brown", TagColour.Orange),
            ("dark-green", TagColour.Green),
            ("dark-teal", TagColour.Teal),
            ("dark-blue", TagColour.Blue),
            ("dark-purple", TagColour.Purple),
            ("dark-warm-gray", TagColour.Cyan),
            ("light-pink", TagColour.Red),
            ("light-red", TagColour.Red),
            ("light-orange", TagColour.Orange),
            ("light-yellow", TagColour.Yellow),
            ("light-green", TagColour.Green),
            ("light-teal", TagColour.Teal),
            ("light-blue", TagColour.Blue),
            ("light-purple", TagColour.Purple),
            ("light-warm-gray", TagColour.Cyan));
    }

    [Fact]
    public async Task A_tag_of_Hasana_with_the_same_name_is_reused_and_keeps_its_colour()
    {
        long tagId;
        await using (HasanaDbContext seed = _workspace.Server.OpenDatabase())
        {
            Tag existing = new() { Name = "Urgent", Colour = TagColour.Purple };
            seed.Tags.Add(existing);
            await seed.SaveChangesAsync(Ct);
            tagId = existing.Id;
        }

        _crawl.Asana.Changed["workspaces/100/tags"] = """{"data":[{"gid":"700","name":"urgent","color":"dark-red"}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the hero","tags":[{"gid":"700","name":"urgent"}],"num_subtasks":0}]}""";
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Tag tag = await db.Tags.SingleAsync(Ct);
        Assert.Equal(tagId, tag.Id);
        Assert.Equal(TagColour.Purple, tag.Colour);
        Assert.Null(tag.ImportLoadId);
        Assert.Equal(1, await db.TaskTags.CountAsync(link => link.TagId == tagId, Ct));
    }

    [Fact]
    public async Task Listing_an_existing_tag_in_an_imported_project_reaches_the_projects_that_already_list_it()
    {
        long other = await _lead.CreateProjectAsync("Autumn release", await TeamIdAsync("Art"));
        await _lead.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = other, Name = "Urgent" }, Ct);
        _crawl.Asana.Changed["workspaces/100/tags"] = """{"data":[{"gid":"700","name":"urgent","color":"dark-red"}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the hero","tags":[{"gid":"700","name":"urgent"}],"num_subtasks":0}]}""";
        await _crawl.CrawlAsync();
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_workspace.Admin.Browser).WatchAsync(new LiveItem(LiveItemKind.ProjectTags, other), signal.SignalAsync);

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await signal.WaitAsync();
    }

    [Fact]
    public async Task Each_project_gets_its_own_copy_of_a_custom_field_with_the_values_of_all_its_tasks_even_one_listed_in_two_projects()
    {
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        OfferFields(("1001", "Spring release"), "c1", "c2");
        OfferFields(("1002", "Old site"), "c1");
        _crawl.Asana.Changed["workspaces/100/custom_fields"] = """
            {"data":[{"gid":"c1","name":"Effort","type":"number"},
            {"gid":"c2","name":"Stage","type":"enum","enum_options":[{"gid":"o1","name":"Draft"},{"gid":"o2","name":"Final"}]}]}
            """;
        string shared = """{"gid":"2001","name":"Shared","num_subtasks":0,"custom_fields":[{"gid":"c1","number_value":5},{"gid":"c2","enum_value":{"gid":"o2","name":"Final"}}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = "{\"data\":[" + shared + "]}";
        _crawl.Asana.Changed["projects/1002/tasks"] = "{\"data\":[" + shared + """,{"gid":"2004","name":"Only here","num_subtasks":0,"custom_fields":[{"gid":"c1","number_value":8}]}]}""";
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Bulk(), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<CustomField> fields = await db.CustomFields.Include(field => field.Project).OrderBy(field => field.Project.Name).ThenBy(field => field.Position).ToListAsync(Ct);
        Assert.Equal(["Old site/Effort", "Spring release/Effort", "Spring release/Stage"], fields.Select(field => $"{field.Project.Name}/{field.Name}"));
        TaskItem sharedTask = await db.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct);
        List<TaskFieldValue> values = await db.TaskFieldValues.Include(value => value.Option).Where(value => value.TaskId == sharedTask.Id).ToListAsync(Ct);
        Assert.Equal(3, values.Count);
        Assert.Equal([5m, 5m], values.Where(value => value.Number != null).Select(value => value.Number!.Value));
        Assert.Equal(fields.Select(field => field.Id).Order(), values.Select(value => value.CustomFieldId).Order());
        Assert.Equal("Final", values.Single(value => value.OptionId != null).Option!.Name);
        TaskItem onlyHere = await db.Tasks.SingleAsync(task => task.AsanaGid == "2004", Ct);
        Assert.Equal(8m, (await db.TaskFieldValues.SingleAsync(value => value.TaskId == onlyHere.Id, Ct)).Number);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fields_of_one_project_that_the_workspace_does_not_list_keep_their_kind_options_and_values(bool isListRefused)
    {
        _crawl.Asana.Changed["projects/1001"] = """
            {"data":{"gid":"1001","name":"Spring release","archived":false,"team":{"gid":"500","name":"Art"},"custom_field_settings":[
            {"gid":"1","custom_field":{"gid":"c1","name":"Stage","type":"enum","resource_subtype":"enum","enum_options":[{"gid":"o1","name":"Final"},{"gid":"o2","name":"Draft"},{"gid":"o3","name":"Cut"}]}},
            {"gid":"2","custom_field":{"gid":"c2","name":"Effort","type":"number","resource_subtype":"number"}},
            {"gid":"3","custom_field":{"gid":"c3","name":"Remark","type":"text","resource_subtype":"text"}},
            {"gid":"4","custom_field":{"gid":"c4","name":"Platforms","type":"multi_enum","resource_subtype":"multi_enum","enum_options":[{"gid":"o4","name":"Web"},{"gid":"o5","name":"Phone"}]}}]}}
            """;
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Build the hero","num_subtasks":0,"custom_fields":[
            {"gid":"c1","enum_value":{"gid":"o2","name":"Draft"},"display_value":"Draft"},{"gid":"c2","number_value":5,"display_value":"5"},
            {"gid":"c3","text_value":"Ask Lina","display_value":"Ask Lina"},{"gid":"c4","display_value":"Web, Phone"}]}]}
            """;
        if (!isListRefused)
            _crawl.Asana.Changed["workspaces/100/custom_fields"] = """{"data":[{"gid":"c9","name":"Budget","type":"number"}]}""";
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        List<CustomField> fields = await db.CustomFields.Include(field => field.Options).OrderBy(field => field.Position).ToListAsync(Ct);
        Assert.Equal([("Stage", CustomFieldKind.Dropdown), ("Effort", CustomFieldKind.Number), ("Remark", CustomFieldKind.Text), ("Platforms", CustomFieldKind.Text)],
            fields.Select(field => (field.Name, field.Kind)));
        Assert.Equal(["Final", "Draft", "Cut"], fields[0].Options.OrderBy(option => option.Position).Select(option => option.Name));
        Assert.All(fields.Skip(1), field => Assert.Empty(field.Options));
        List<TaskFieldValue> values = await db.TaskFieldValues.Include(value => value.Option).OrderBy(value => value.CustomField.Position).ToListAsync(Ct);
        Assert.Equal([("Draft", null, null), (null, 5m, null), (null, null, "Ask Lina"), (null, null, "Web, Phone")],
            values.Select(value => (value.Option?.Name, value.Number, value.Text)));
    }

    [Fact]
    public async Task Sections_among_the_subtasks_become_subtask_sections_and_are_no_tasks()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the hero","num_subtasks":5}]}""";
        _crawl.Asana.Changed["tasks/2001/subtasks"] = """
            {"data":[{"gid":"2010","name":"Design","resource_subtype":"section"},{"gid":"2011","name":"Sketch"},{"gid":"2012","name":"Ink"},
            {"gid":"2013","name":"Review","resource_subtype":"section"},{"gid":"2014","name":"Sign off"}]}
            """;
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem parent = await db.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct);
        List<SubtaskSection> sections = await db.SubtaskSections.Where(section => section.TaskId == parent.Id).OrderBy(section => section.Position).ToListAsync(Ct);
        Assert.Equal(["Design", "Review"], sections.Select(section => section.Name));
        List<TaskItem> subtasks = await db.Tasks.Where(task => task.ParentId == parent.Id).OrderBy(task => task.SectionId).ThenBy(task => task.Position).ToListAsync(Ct);
        Assert.Equal(["Sketch", "Ink", "Sign off"], subtasks.Select(task => task.Name));
        Assert.Equal([sections[0].Id, sections[0].Id, sections[1].Id], subtasks.Select(task => task.SectionId));
        Assert.Equal([1, 2, 1], subtasks.Select(task => task.Position));
    }

    [Fact]
    public async Task An_assignee_outside_the_projects_team_keeps_the_assignment()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """{"data":[{"gid":"2001","name":"Build the hero","assignee":{"gid":"601","name":"Nour Aziz"},"num_subtasks":0}]}""";
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        long nour = await db.People.Where(person => person.Email == "nour@example.com").Select(person => person.Id).SingleAsync(Ct);
        TaskItem task = await db.Tasks.SingleAsync(item => item.AsanaGid == "2001", Ct);
        Assert.Equal(nour, task.AssigneeId);
        Assert.Equal(await TeamIdAsync(), task.AssigneeTeamId);
    }

    [Fact]
    public async Task Likes_of_comments_are_stored_and_a_person_Asana_does_not_name_gets_a_name_from_their_address()
    {
        _crawl.Asana.Changed["tasks/2001/stories"] = """
            {"data":[{"gid":"4001","type":"comment","text":"Looks good","created_by":{"gid":"600","name":"Lina Haddad"},
            "likes":[{"gid":"901","user":{"gid":"601","name":"Nour Aziz"}},{"gid":"902","user":{"gid":"699"}}]}]}
            """;
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(2, await db.CommentLikes.CountAsync(Ct));
        Person unnamed = await db.People.SingleAsync(person => person.Email == "asana-699@asana.invalid", Ct);
        Assert.Equal("asana-699", unnamed.Name);
        Assert.NotNull(unnamed.DeactivatedAt);
    }

    /// <summary>Loads a task whose tags are named after their Asana colours, in the given order, and checks the colour each tag gets.</summary>
    private async Task AssertTagColoursAsync(params (string Asana, TagColour Hasana)[] colours)
    {
        string definitions = string.Join(',', colours.Select((colour, index) => $$"""{"gid":"{{700 + index}}","name":"{{colour.Asana}}","color":"{{colour.Asana}}"}"""));
        string tags = string.Join(',', colours.Select((colour, index) => $$"""{"gid":"{{700 + index}}","name":"{{colour.Asana}}"}"""));
        _crawl.Asana.Changed["workspaces/100/tags"] = $$"""{"data":[{{definitions}}]}""";
        _crawl.Asana.Changed["projects/1001/tasks"] = $$"""{"data":[{"gid":"2001","name":"Build the hero","tags":[{{tags}}],"num_subtasks":0}]}""";
        await _crawl.CrawlAsync();

        await _crawl.Load.StartAsync(Trial(await ProjectIdAsync("Spring release")), Ct);
        Assert.Equal(ImportLoadState.Finished, (await _crawl.UntilLoadedAsync()).Load!.State);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Dictionary<string, TagColour> made = await db.Tags.ToDictionaryAsync(tag => tag.Name, tag => tag.Colour, Ct);
        Assert.All(colours, colour => Assert.Equal(colour.Hasana, made[colour.Asana]));
    }

    private void OfferFields((string Gid, string Name) project, params string[] fields)
    {
        JsonArray settings = new(fields.Select(gid => (JsonNode)new JsonObject { ["custom_field"] = new JsonObject { ["gid"] = gid } }).ToArray());
        JsonObject record = new()
        {
            ["gid"] = project.Gid,
            ["name"] = project.Name,
            ["archived"] = false,
            ["team"] = new JsonObject { ["gid"] = $"5{project.Gid}", ["name"] = "Art" },
            ["custom_field_settings"] = settings,
        };
        _crawl.Asana.Changed[$"projects/{project.Gid}"] = new JsonObject { ["data"] = record }.ToJsonString();
    }

    private static ImportLoadForm Trial(long project) => new() { Kind = ImportLoadKind.Trial, ProjectIds = [project] };

    private static ImportLoadForm Bulk() => new() { Kind = ImportLoadKind.Bulk };

    private async Task<long> TeamIdAsync(string name)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == name).Select(team => team.Id).SingleAsync(Ct);
    }

    private async Task<long> ProjectIdAsync(string name) => (await _crawl.Import.GetAsync(Ct)).Projects.Single(project => project.Name == name).Id;

    private async Task<long> TeamIdAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Teams.Where(team => team.Name == "Art").Select(team => team.Id).SingleAsync(Ct);
    }
}
