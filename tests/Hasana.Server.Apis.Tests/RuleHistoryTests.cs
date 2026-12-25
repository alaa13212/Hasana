using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Rules;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What a Rule's runs tell, to whom and for how long.</summary>
public sealed class RuleHistoryTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private RuleCast _rules = null!;
    private long _doing;

    public async ValueTask InitializeAsync()
    {
        (_cast, _rules) = await RuleCast.StartWithWorkersAsync(postgres);
        _doing = await _rules.AddSectionAsync("Doing");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Runs_are_told_newest_first_with_who_set_them_off_and_what_each_action_did()
    {
        long rule = await _rules.MakeAsync(("File it", RuleCast.Added), RuleCast.MoveTo(_doing), RuleCast.Set(WorkStatus.InProgress));
        long filed = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Filed");
        await _rules.RunAsync();
        Assert.False((await RuleAsync(rule)).Recent!.HasLastSkipped);
        await _cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _cast.ProjectId, SectionId = _doing }, Ct);
        long skipped = await _cast.Sami.QuickAddAsync(_cast.ProjectId, "Skipped");
        await _rules.RunAsync();

        RuleRunList read = await ReadAsync(_cast.Omar, rule);

        Assert.Equal(2, read.Total);
        Assert.Equal([(skipped, "Skipped", "Sami Nasser"), (filed, "Filed", "Mona Al-Saud")], read.Runs.Select(run => (run.Task.Id, run.Task.Name!, run.SetOffBy!.Name)));
        Assert.All(read.Runs, run => Assert.Equal((RuleTriggerKind.AddedToProject, _cast.ProjectId), (run.Trigger, run.Task.PageProjectId)));
        Assert.Equal([(true, Refusal.UnknownSection), (false, null)], read.Runs[0].Actions.Select(action => (action.IsSkipped, action.SkippedFor)));
        Assert.Equal([false, false], read.Runs[1].Actions.Select(action => action.IsSkipped));
        Assert.Equal(new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.InProgress), read.Runs[1].Actions[1].Effect);
        Assert.Equal((2, true, read.Runs[0].At), ((await RuleAsync(rule)).Recent!.Count, (await RuleAsync(rule)).Recent!.HasLastSkipped, (await RuleAsync(rule)).Recent!.LastAt));
    }

    [Fact]
    public async Task The_mark_for_a_skipped_action_goes_once_a_later_run_skips_none()
    {
        long rule = await MakeDeepAsync();
        long parent = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Poster");
        await _rules.RunAsync();
        await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Part" }, Ct);
        await _rules.RunAsync();
        Assert.True((await RuleAsync(rule)).Recent!.HasLastSkipped);

        await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Next");
        await _rules.RunAsync();

        Assert.False((await RuleAsync(rule)).Recent!.HasLastSkipped);
    }

    [Fact]
    public async Task A_run_on_a_task_the_reader_may_not_read_tells_neither_the_task_nor_what_the_actions_did_nor_who()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long rule = await _rules.MakeAsync(("File it", RuleCast.Added), RuleCast.MoveTo(_doing), RuleCast.Set(WorkStatus.InProgress));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Hidden sketch");
        await _rules.RunAsync();
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await _cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = task, ProjectId = _cast.ProjectId }, Ct);

        RuleRunView hidden = Assert.Single((await ReadAsync(_cast.Omar, rule)).Runs);

        Assert.Equal((RuleRunTask.PRIVATE, null), (hidden.Task, hidden.SetOffBy));
        Assert.Equal([new RuleRunActionView(1, false, null, null), new RuleRunActionView(2, false, null, null)], hidden.Actions);
        Assert.Equal("Hidden sketch", Assert.Single((await ReadAsync(_cast.Mona, rule)).Runs).Task.Name);
    }

    [Fact]
    public async Task The_runs_of_a_private_project_s_rule_are_unknown_to_whoever_may_not_read_it()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long rule = await _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(hidden), Name = "Start", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] });

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => ReadAsync(_cast.Omar, rule));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => ReadAsync(_cast.Mona, TestWorkspace.UNKNOWN_ID));
    }

    [Fact]
    public async Task A_deleted_task_s_run_stays_without_its_name_and_goes_with_the_task_when_that_is_purged()
    {
        long rule = await _rules.MakeAsync(("Start", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _rules.RunAsync();
        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Mona.Browser).DeleteTaskAsync(task, Ct);

        RuleRunView run = Assert.Single((await ReadAsync(_cast.Mona, rule)).Runs);
        Assert.Equal((null, true), (run.Task.Name, run.Task.IsDeleted));
        Assert.NotNull(run.Actions[0].Effect);

        await _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser).PurgeAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = task }, Ct);
        Assert.Empty((await ReadAsync(_cast.Mona, rule)).Runs);
    }

    [Fact]
    public async Task Runs_older_than_30_days_are_gone_from_the_list_and_then_for_good()
    {
        long rule = await _rules.MakeAsync(("Start", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _rules.RunAsync();
        await using HasanaDbContext db = _cast.Workspace.OpenDatabase();
        await AgeAsync(db, TimeSpan.FromDays(29.9));
        await _cast.Workspace.Server.RunCheckAsync<OldRuleRunWorker>();
        Assert.Equal(1, (await ReadAsync(_cast.Mona, rule)).Total);

        await AgeAsync(db, TimeSpan.FromDays(0.2));
        Assert.Equal(0, (await ReadAsync(_cast.Mona, rule)).Total);
        Assert.Null((await RuleAsync(rule)).Recent);

        await _cast.Workspace.Server.RunCheckAsync<OldRuleRunWorker>();
        Assert.False(await db.RuleRuns.AnyAsync(Ct));
    }

    [Fact]
    public async Task Runs_are_read_by_the_page_up_to_a_limit_and_all_are_counted()
    {
        long rule = await _rules.MakeAsync(("Start", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        int most = RuleRunsQuery.PAGE_SIZE * RuleRunsQuery.MAX_PAGES;
        await using (HasanaDbContext db = _cast.Workspace.OpenDatabase())
        {
            DateTimeOffset now = _cast.Workspace.Server.Clock.GetUtcNow();
            db.RuleRuns.AddRange(Enumerable.Range(0, most).Select(_ => new RuleRun { RuleId = rule, TaskId = task, At = now, Trigger = RuleTriggerKind.AddedToProject, SetOffByKind = ActorKind.Hasana }));
            await db.SaveChangesAsync(Ct);
        }

        await _rules.RunAsync();

        foreach ((int pages, int read) in new[] { (0, RuleRunsQuery.PAGE_SIZE), (2, 2 * RuleRunsQuery.PAGE_SIZE), (int.MaxValue, most) })
        {
            RuleRunList runs = await _rules.Of(_cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule, Pages = pages }, Ct);
            Assert.Equal((most + 1, read), (runs.Total, runs.Runs.Count));
        }
    }

    [Fact]
    public async Task Whoever_may_read_the_project_hears_of_a_run_and_others_may_not_listen()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        await _rules.MakeAsync(("Start", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _cast.Workspace.Server.ChangeFeed(_cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.RuleRuns, _cast.ProjectId), signal.SignalAsync);

        await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _rules.RunAsync();

        await signal.WaitAsync();
        await using HubConnection connection = _cast.Workspace.Server.Connect(_cast.Omar.Browser);
        await connection.StartAsync(Ct);
        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync(LiveUpdateMessages.WATCH, new LiveItem(LiveItemKind.RuleRuns, hidden), Ct));
    }

    [Fact]
    public async Task Whoever_looks_at_the_runs_hears_when_a_task_in_one_is_renamed_deleted_restored_purged_or_hidden()
    {
        await _rules.MakeAsync(("Start", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long other = await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        long moved = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Moved");
        await _rules.RunAsync();
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = moved, ProjectId = other }, Ct);
        await _cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = moved, ProjectId = _cast.ProjectId }, Ct);
        IDeletionService deletion = _cast.Workspace.Server.Api<IDeletionService>(_cast.Mona.Browser);
        IDeletionService admin = _cast.Workspace.Server.Api<IDeletionService>(_cast.Workspace.Admin.Browser);
        IProjectService projects = _cast.Workspace.Server.Api<IProjectService>(_cast.Mona.Browser);
        DeletedItemForm deleted = new() { Kind = DeletedKind.Task, Id = task };
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _cast.Workspace.Server.ChangeFeed(_cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.RuleRuns, _cast.ProjectId), signal.SignalAsync);

        await HearsAsync(() => _cast.Mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = task, Name = "Poster" }, Ct));
        await HearsAsync(() => deletion.DeleteTaskAsync(task, Ct));
        await HearsAsync(() => admin.RestoreAsync(deleted, Ct));
        await HearsAsync(() => deletion.DeleteTaskAsync(task, Ct));
        await HearsAsync(() => admin.PurgeAsync(deleted, Ct));
        await HearsAsync(() => projects.SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = other, Visibility = ItemVisibility.Private }, Ct));

        async Task HearsAsync(Func<Task> change)
        {
            await signal.DrainAsync();
            await change();
            await signal.WaitAsync();
        }
    }

    [Fact]
    public async Task A_run_an_attempt_broke_off_is_one_run_and_its_conditions_are_not_asked_again()
    {
        RuleForm form = new()
        {
            Holder = RuleHolder.OfProject(_cast.ProjectId),
            Name = "Close",
            Trigger = RuleCast.Added,
            Conditions = new() { Conditions = [new() { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.ToDo)] }] },
            Actions = [RuleCast.Set(WorkStatus.Done), RuleCast.MoveTo(_doing)],
        };
        long rule = await _rules.MakeAsync(_cast.Mona, form);
        long task;
        await using (await FailingWrites.OfMovesAsync(_cast))
        {
            task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
            await _rules.RunUntilFailedAsync(1);
        }

        Assert.Equal((WorkStatus.Done, "Doing"), await _rules.OutcomeAsync(task));
        Assert.Equal([1, 2], Assert.Single((await ReadAsync(_cast.Mona, rule)).Runs).Actions.Select(action => action.Position));
    }

    [Fact]
    public async Task Another_project_s_rule_that_set_one_off_is_named_only_to_whoever_may_read_that_project()
    {
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        await _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(secret), Name = "Hidden close", Trigger = RuleCast.Gets(WorkStatus.InProgress), Actions = [RuleCast.Set(WorkStatus.Done)] });
        long rule = await _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(_cast.ProjectId), Name = "File", Trigger = RuleCast.Completed, CanBeSetOffByRules = true, Actions = [RuleCast.MoveTo(_doing)] });
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = task, ProjectId = secret }, Ct);
        await _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await _rules.RunAsync();

        Assert.Equal("Hidden close", Assert.Single((await ReadAsync(_cast.Mona, rule)).Runs).SetOffBy!.Name);
        RuleRunView told = Assert.Single((await ReadAsync(_cast.Omar, rule)).Runs);
        Assert.Equal((ActorKind.Rule, false), (told.SetOffBy!.Kind, told.SetOffBy.IsNamed));
    }

    private Task<RuleRunList> ReadAsync(TestWorkspace.Member reader, long ruleId) => _rules.Of(reader).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct);

    private async Task<RuleView> RuleAsync(long ruleId) => (await _rules.Of(_cast.Mona).GetRulesAsync(_cast.ProjectId, Ct)).Rules.Single(rule => rule.Id == ruleId);

    private Task<long> MakeDeepAsync() =>
        _rules.MakeAsync(_cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(_cast.ProjectId), Name = "Deep", Trigger = RuleCast.Added, CanRunOnSubtasks = true, Actions = [RuleCast.MoveTo(_doing)] });

    /// <summary>Makes every run older by <paramref name="time" />.</summary>
    private static Task AgeAsync(HasanaDbContext db, TimeSpan time) => db.RuleRuns.ExecuteUpdateAsync(setters => setters.SetProperty(run => run.At, run => run.At - time), Ct);
}
