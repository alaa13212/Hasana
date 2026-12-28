using Hasana.Application.Comments;
using Hasana.Application.Import;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Domain.Activity;
using Hasana.Domain.Comments;
using Hasana.Domain.Import;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Import;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Server.Apis.Tests;

/// <summary>Recurring Asana tasks and the links between Asana tasks, as a load brings them in.</summary>
public sealed class AsanaLinkImportTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private AsanaCrawlDriver _crawl = null!;
    private TestWorkspace.Member _lina = null!;
    private long _art;

    private IImportLoadService Load => _workspace.Server.Api<IImportLoadService>(_workspace.Admin.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkersWithScanner);
        _crawl = new AsanaCrawlDriver(_workspace);
        _art = await _workspace.CreateTeamAsync("Art");
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _crawl.Offer(("1001", "Spring release", "Art"), ("1002", "Old site", "Art"));
        _crawl.Staff([("600", "Lina Haddad", "lina@example.com")]);
        _crawl.Asana.Changed["tasks/2001/subtasks"] = """{"data":[{"gid":"2003","name":"Crop the photos","completed":false,"num_subtasks":1}]}""";
        _crawl.Asana.Changed["tasks/2003/subtasks"] = """{"data":[{"gid":"2005","name":"Resize the photos","completed":false,"num_subtasks":0}]}""";
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Links_to_Asana_tasks_become_Mentions_that_relate_the_tasks_across_projects_but_not_to_their_subtasks_at_any_depth()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":1,
            "notes":"Copy: https://app.asana.com/1/100/project/1001/task/2002?focus=true&sort_by=due_date#top and the crop https://app.asana.com/0/0/2003/f and the resize https://app.asana.com/0/0/2005"},
            {"gid":"2002","name":"Write copy","completed":false,"num_subtasks":0}]}
            """;
        _crawl.Asana.Changed["projects/1002/tasks"] = """{"data":[{"gid":"2004","name":"Archive the old site","completed":false,"num_subtasks":0}]}""";
        _crawl.Asana.Changed["tasks/2004/stories"] = """
            {"data":[{"gid":"4005","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":"Wait for https://app.asana.com/0/1001/2001 first","created_by":{"gid":"600","name":"Lina Haddad"}}]}
            """;
        await _crawl.CrawlAsync();

        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Dictionary<string, long> ids = await db.Tasks.ToDictionaryAsync(task => task.AsanaGid!, task => task.Id, Ct);
        TaskItem hero = await db.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct);
        Assert.Equal($"Copy: [](hasana:task/{ids["2002"]}) and the crop [](hasana:task/{ids["2003"]}) and the resize [](hasana:task/{ids["2005"]})", hero.Description);
        Comment comment = await db.Comments.Include(row => row.Mentions).SingleAsync(row => row.TaskId == ids["2004"], Ct);
        Assert.Equal($"Wait for [](hasana:task/{ids["2001"]}) first", comment.Body);
        Assert.Equal(ids["2001"], Assert.Single(comment.Mentions, mention => mention.Kind == MentionKind.Task).TargetId);
        List<(long, long)> links = (await db.RelatedTasks.Select(link => new { link.TaskId, link.RelatedId }).ToListAsync(Ct)).Select(link => (link.TaskId, link.RelatedId)).Order().ToList();
        Assert.Equal(new List<(long, long)> { (ids["2001"], ids["2002"]), (ids["2001"], ids["2004"]), (ids["2002"], ids["2001"]), (ids["2004"], ids["2001"]) }.Order(), links);
        Assert.DoesNotContain(await db.TaskActivities.Select(activity => activity.Kind).ToListAsync(Ct), kind => kind == ActivityKind.RelatedTaskAdded);
    }

    [Fact]
    public async Task A_link_to_an_Asana_task_the_load_did_not_bring_in_stays_as_it_was_written()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"See https://app.asana.com/0/1002/2004 and https://app.asana.com/0/1001/list"}]}
            """;
        await _crawl.CrawlAsync();
        long project = (await _crawl.Import.GetAsync(Ct)).Projects.Single(row => row.Name == "Spring release").Id;

        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Trial, ProjectIds = [project] }, Ct);
        await _crawl.UntilLoadedAsync();

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal("See https://app.asana.com/0/1002/2004 and https://app.asana.com/0/1001/list", (await db.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct)).Description);
        Assert.Empty(await db.RelatedTasks.ToListAsync(Ct));
    }

    [Fact]
    public async Task A_recurring_Asana_task_arrives_as_a_one_off_task_and_nobody_is_told()
    {
        _crawl.Asana.Changed["projects/1001/tasks"] = """
            {"data":[{"gid":"2001","name":"Weekly report","completed":false,"due_on":"2025-03-07","num_subtasks":0,"assignee":{"gid":"600","name":"Lina Haddad"},
            "recurrence":{"type":"weekly","data":{"days_of_week":[5]}}}]}
            """;
        await _crawl.CrawlAsync();

        await Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct);
        AsanaImportView view = await _crawl.UntilLoadedAsync();

        Assert.Equal(ImportLoadState.Finished, view.Load!.State);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        TaskItem report = await db.Tasks.SingleAsync(task => task.AsanaGid == "2001", Ct);
        Assert.Null(report.Repeat);
        Assert.Equal(new DateOnly(2025, 3, 7), report.DueDate);
        Assert.Empty(await db.InboxItems.Where(item => item.TaskId != null).ToListAsync(Ct));
    }

    [Fact]
    public async Task A_link_to_a_task_already_related_to_its_most_becomes_a_Mention_that_relates_nothing()
    {
        OfferCrowdedTask();
        long load = await _crawl.LoadUntilLinkingAsync();
        long[] pages = await AddPagesAsync(RelatedTask.MAX_PER_TASK);
        Dictionary<string, long> ids = await TaskIdsAsync();
        await RelateAsync(ids["2004"], pages);

        await _crawl.RunSliceAsync(load);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal($"See [](hasana:task/{ids["2004"]})", (await db.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct)).Description);
        Assert.Equal(RelatedTask.MAX_PER_TASK, await db.RelatedTasks.CountAsync(link => link.TaskId == ids["2004"], Ct));
        Assert.False(await db.RelatedTasks.AnyAsync(link => link.TaskId == ids["2001"], Ct));
        Assert.Equal(ImportLoadState.Finished, (await db.ImportLoads.SingleAsync(row => row.Id == load, Ct)).State);
    }

    [Fact]
    public async Task A_task_related_by_someone_else_as_the_load_mentions_it_is_never_related_to_more_than_its_most()
    {
        OfferCrowdedTask();
        long load = await _crawl.LoadUntilLinkingAsync();
        long[] pages = await AddPagesAsync(RelatedTask.MAX_PER_TASK);
        Dictionary<string, long> ids = await TaskIdsAsync();
        await RelateAsync(ids["2004"], pages[..^1]);
        await using HasanaDbContext rival = _workspace.Server.OpenDatabase();
        await using IDbContextTransaction relating = await rival.Database.BeginTransactionAsync(Ct);
        long crowded = ids["2004"];
        long last = pages[^1];
        await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {crowded} FOR NO KEY UPDATE", Ct);
        rival.RelatedTasks.AddRange(new RelatedTask { TaskId = crowded, RelatedId = last }, new RelatedTask { TaskId = last, RelatedId = crowded });
        await rival.SaveChangesAsync(Ct);

        Task linking = _crawl.RunSliceAsync(load);
        await Task.WhenAny(linking, _workspace.WaitForBlockedAsync(1));
        await relating.CommitAsync(Ct);
        await linking;

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(RelatedTask.MAX_PER_TASK, await db.RelatedTasks.CountAsync(link => link.TaskId == crowded, Ct));
        Assert.Equal($"See [](hasana:task/{crowded})", (await db.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct)).Description);
    }

    [Fact]
    public async Task A_description_edited_as_the_load_writes_its_links_stays_as_edited()
    {
        OfferHeroLinkingCopy();
        long load = await _crawl.LoadUntilLinkingAsync();
        Dictionary<string, long> ids = await TaskIdsAsync();
        long hero = ids["2001"];
        await using HasanaDbContext rival = _workspace.Server.OpenDatabase();
        await using IDbContextTransaction editing = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync($"UPDATE tasks SET description = {"Copy: https://app.asana.com/0/1001/2002 is checked"}, description_version = description_version + 1 WHERE id = {hero}", Ct);

        Task linking = _crawl.RunSliceAsync(load);
        await Task.WhenAny(linking, _workspace.WaitForBlockedAsync(1));
        await editing.CommitAsync(Ct);
        await linking;

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal("Copy: https://app.asana.com/0/1001/2002 is checked", (await db.Tasks.SingleAsync(task => task.Id == hero, Ct)).Description);
        Assert.Empty(await db.RelatedTasks.ToListAsync(Ct));
    }

    [Fact]
    public async Task Links_to_Asana_tasks_that_a_person_writes_during_the_load_stay_as_written_and_relate_nothing()
    {
        const string described = "Mine: https://app.asana.com/0/1002/2004";
        const string edited = "Changed: https://app.asana.com/0/1002/2004";
        const string added = "New: https://app.asana.com/0/1002/2004";
        _crawl.Staff([("600", "Lina Haddad", _lina.Email)]);
        OfferHeroLinkingCopy();
        OfferCommentOnHero();
        long load = await _crawl.LoadUntilLinkingAsync();
        long hero = (await TaskIdsAsync())["2001"];
        await _lina.DescribeAsync(hero, described);
        ICommentService comments = _workspace.Server.Api<ICommentService>(_lina.Browser);
        long imported = Assert.Single(await comments.GetCommentsAsync(hero, Ct)).Id;
        await comments.EditCommentAsync(new EditCommentForm { CommentId = imported, Body = edited }, Ct);
        await comments.AddCommentAsync(new NewCommentForm { TaskId = hero, Body = added }, Ct);

        await _crawl.RunSliceAsync(load);

        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal(ImportLoadState.Finished, (await db.ImportLoads.SingleAsync(row => row.Id == load, Ct)).State);
        Assert.Equal(described, (await db.Tasks.SingleAsync(task => task.Id == hero, Ct)).Description);
        List<Comment> written = await db.Comments.Include(comment => comment.Mentions).Where(comment => comment.TaskId == hero).OrderBy(comment => comment.Id).ToListAsync(Ct);
        Assert.Equal([edited, added], written.Select(comment => comment.Body));
        Assert.All(written, comment => Assert.Empty(comment.Mentions));
        Assert.Empty(await db.RelatedTasks.ToListAsync(Ct));
    }

    [Fact]
    public async Task The_links_a_failed_link_step_could_not_make_leave_out_comments_people_added_and_keep_imported_texts_people_changed()
    {
        OfferHeroLinkingCopy();
        OfferCommentOnHero();
        long load = await _crawl.LoadUntilLinkingAsync();
        Dictionary<string, long> ids = await TaskIdsAsync();
        await FailLinkingEveryTryAsync(load);
        await _lina.DescribeAsync(ids["2001"], "Copy, checked: https://app.asana.com/0/1001/2002");
        await _workspace.Server.Api<ICommentService>(_lina.Browser).AddCommentAsync(new NewCommentForm { TaskId = ids["2002"], Body = "See https://app.asana.com/0/1001/2001" }, Ct);

        UnmadeImportLinks unmade = (await _crawl.Import.GetAsync(Ct)).Load!.UnmadeLinks;

        Assert.Equal([(ids["2001"], ids["2002"]), (ids["2001"], ids["2004"])], unmade.Shown.Select(link => (link.Task.Id, link.Linked.Id)));
        Assert.False(unmade.HasMore);
    }

    [Fact]
    public async Task A_failed_link_step_keeps_what_the_load_brought_in_and_succeeds_when_run_again()
    {
        OfferHeroLinkingCopy();
        long load = await _crawl.LoadUntilLinkingAsync();
        Dictionary<string, long> ids = await TaskIdsAsync();
        using (FailRelating())
            await Assert.ThrowsAnyAsync<Exception>(() => _crawl.RunSliceAsync(load));

        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            Assert.Equal(ImportLoadState.Running, (await db.ImportLoads.SingleAsync(row => row.Id == load, Ct)).State);
            Assert.Equal("Copy: https://app.asana.com/0/1001/2002", (await db.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct)).Description);
        }

        await _crawl.RunSliceAsync(load);

        await using HasanaDbContext after = _workspace.Server.OpenDatabase();
        Assert.Equal(ImportLoadState.Finished, (await after.ImportLoads.SingleAsync(row => row.Id == load, Ct)).State);
        Assert.Equal($"Copy: [](hasana:task/{ids["2002"]})", (await after.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct)).Description);
        Assert.True(await after.RelatedTasks.AnyAsync(link => link.TaskId == ids["2001"] && link.RelatedId == ids["2002"], Ct));
    }

    [Fact]
    public async Task A_link_step_that_fails_every_try_fails_the_load_which_keeps_its_tasks_lists_the_links_it_could_not_make_and_counts_as_the_bulk_import()
    {
        OfferHeroLinkingCopy();
        long load = await _crawl.LoadUntilLinkingAsync();
        Dictionary<string, long> ids = await TaskIdsAsync();

        await FailLinkingEveryTryAsync(load);

        AsanaImportView view = await _crawl.Import.GetAsync(Ct);
        Assert.Equal((ImportLoadState.Failed, true), (view.Load!.State, view.Load.IsKept));
        Assert.Equal(ids.Count, view.Load.Added.Tasks);
        UnmadeImportLink unmade = Assert.Single(view.Load.UnmadeLinks.Shown);
        Assert.Equal((ids["2001"], "Build the hero", ids["2002"], "Write copy"), (unmade.Task.Id, unmade.Task.Name, unmade.Linked.Id, unmade.Linked.Name));
        Assert.False(view.Load.UnmadeLinks.HasMore);
        Assert.True(view.HasBulkImport);
        Assert.All(view.Projects.Where(project => project.IsCrawled), project => Assert.True(project.IsImported));
        IReadOnlyList<InboxItemView> notices = await _workspace.Server.Api<IInboxService>(_workspace.Admin.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        Assert.Single(notices, item => item.Kind == NoticeKind.ImportLinksFailed);
        Assert.DoesNotContain(notices, item => item.Kind is NoticeKind.ImportFailed or NoticeKind.ImportFinished);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Equal("Copy: https://app.asana.com/0/1001/2002", (await db.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct)).Description);
        Assert.Equal(IImportProgress.STEP_TRIES, (await db.ImportLoads.SingleAsync(row => row.Id == load, Ct)).LinkFailures);
    }

    [Fact]
    public async Task A_load_whose_link_step_fails_every_try_still_says_once_that_comments_on_status_updates_are_left_out()
    {
        OfferHeroLinkingCopy();
        long load = await _crawl.LoadUntilLinkingAsync();

        await FailLinkingEveryTryAsync(load);

        Assert.Single((await _crawl.ReportAsync()).Entries, entry => entry is { Kind: ImportReportKind.StatusUpdateCommentsLeftOut, IsAboutWholeLoad: true });
    }

    [Fact]
    public async Task A_trial_whose_link_step_fails_every_try_stays_until_it_is_removed()
    {
        OfferHeroLinkingCopy();
        long load = await _crawl.LoadUntilLinkingAsync(ImportLoadKind.Trial);

        await FailLinkingEveryTryAsync(load);

        await TestWorkspace.AssertRefusedAsync(Refusal.TrialLoaded, () => Load.StartAsync(new ImportLoadForm { Kind = ImportLoadKind.Bulk }, Ct));
        await Load.RemoveTrialAsync(Ct);
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        Assert.Empty(await db.Tasks.IgnoreQueryFilters().Where(task => task.AsanaGid != null).ToListAsync(Ct));
        Assert.Empty(await db.ImportLoads.ToListAsync(Ct));
    }

    [Fact]
    public async Task The_links_a_failed_link_step_could_not_make_are_listed_twenty_at_most()
    {
        const int linked = UnmadeImportLinks.MAX_SHOWN + 2;
        long[] pages = await AddPagesAsync(linked);
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.Database.ExecuteSqlAsync($"UPDATE tasks SET asana_gid = (3000 + array_position({pages}, id) - 1)::text WHERE id = ANY({pages})", Ct);

        string notes = string.Join(" ", Enumerable.Range(0, linked).Select(index => $"https://app.asana.com/0/1/{3000 + index}"));
        _crawl.Asana.Changed["projects/1001/tasks"] = $$"""{"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"{{notes}}"}]}""";
        long load = await _crawl.LoadUntilLinkingAsync(ImportLoadKind.Trial);

        await FailLinkingEveryTryAsync(load);

        UnmadeImportLinks unmade = (await _crawl.Import.GetAsync(Ct)).Load!.UnmadeLinks;
        Assert.Equal(Enumerable.Range(0, UnmadeImportLinks.MAX_SHOWN).Select(index => $"Page {index}"), unmade.Shown.Select(link => link.Linked.Name));
        Assert.True(unmade.HasMore);
    }

    [Fact]
    public async Task A_link_to_a_brought_in_task_in_the_trash_becomes_a_Mention_that_relates_nothing()
    {
        OfferHeroLinkingCopy();
        long load = await _crawl.LoadUntilLinkingAsync();
        Dictionary<string, long> ids = await TaskIdsAsync();
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
            await db.Database.ExecuteSqlAsync($"UPDATE tasks SET deleted_at = now() WHERE id = {ids["2002"]}", Ct);

        await _crawl.RunSliceAsync(load);

        await using HasanaDbContext after = _workspace.Server.OpenDatabase();
        Assert.Equal($"Copy: [](hasana:task/{ids["2002"]})", (await after.Tasks.SingleAsync(task => task.Id == ids["2001"], Ct)).Description);
        Assert.Empty(await after.RelatedTasks.ToListAsync(Ct));
    }

    /// <summary>Has Spring release hold a hero task whose description links to its copy task.</summary>
    private void OfferHeroLinkingCopy() => _crawl.Asana.Changed["projects/1001/tasks"] = """
        {"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"Copy: https://app.asana.com/0/1001/2002"},
        {"gid":"2002","name":"Write copy","completed":false,"num_subtasks":0}]}
        """;

    /// <summary>Has the hero task hold a comment that links to the one task of Old site.</summary>
    private void OfferCommentOnHero() => _crawl.Asana.Changed["tasks/2001/stories"] = """
        {"data":[{"gid":"4005","type":"comment","created_at":"2025-03-01T09:00:00.000Z","text":"See https://app.asana.com/0/1002/2004","created_by":{"gid":"600","name":"Lina Haddad"}}]}
        """;

    /// <summary>Has the hero task link to the one task of Old site.</summary>
    private void OfferCrowdedTask() => _crawl.Asana.Changed["projects/1001/tasks"] = """
        {"data":[{"gid":"2001","name":"Build the hero","completed":false,"num_subtasks":0,"notes":"See https://app.asana.com/0/1002/2004"}]}
        """;

    /// <summary>Adds <paramref name="count" /> tasks to a project of Hasana's own; their ids.</summary>
    private async Task<long[]> AddPagesAsync(int count)
    {
        long project = await _lina.CreateProjectAsync("Pages", _art);
        List<long> pages = [];
        for (int index = 0; index < count; index++)
            pages.Add(await _lina.QuickAddAsync(project, $"Page {index}"));

        return pages.ToArray();
    }

    /// <summary>Runs the link step of the load with every new link of Related tasks failing, as often as it is tried.</summary>
    private async Task FailLinkingEveryTryAsync(long load)
    {
        using FailingWrites failing = FailRelating();
        for (int tried = 1; tried < IImportProgress.STEP_TRIES; tried++)
            await Assert.ThrowsAnyAsync<Exception>(() => _crawl.RunSliceAsync(load));

        await _crawl.RunSliceAsync(load);
    }

    /// <summary>Has every new link of Related tasks fail, as a broken link step would.</summary>
    private FailingWrites FailRelating() => FailingWrites.Of(_workspace.Server, "INSERT INTO related_tasks ");

    private async Task<Dictionary<string, long>> TaskIdsAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Tasks.Where(task => task.AsanaGid != null).ToDictionaryAsync(task => task.AsanaGid!, task => task.Id, Ct);
    }

    /// <summary>Relates the task with the id <paramref name="taskId" /> to each of <paramref name="otherIds" />.</summary>
    private async Task RelateAsync(long taskId, long[] otherIds)
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        foreach (long otherId in otherIds)
            db.RelatedTasks.AddRange(new RelatedTask { TaskId = taskId, RelatedId = otherId }, new RelatedTask { TaskId = otherId, RelatedId = taskId });

        await db.SaveChangesAsync(Ct);
    }
}
