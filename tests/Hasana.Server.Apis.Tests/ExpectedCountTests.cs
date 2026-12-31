using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Reviews;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>How much of what is expected is delivered, as the rows of tasks say it.</summary>
public sealed class ExpectedCountTests(PostgresContainer postgres) : StudioTestsBase(postgres)
{
    [Fact]
    public async Task A_row_counts_what_is_delivered_out_of_what_is_needed_and_nothing_without_a_list()
    {
        long bare = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Bare");
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        long[] items = [await ExpectAsync("Hero"), await ExpectAsync("Video"), await ExpectAsync("Icons")];
        Assert.Equal(new ExpectedProgress(0, 3), (await RowAsync(Cast.TaskId)).Expected);

        await Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(items[0])), Ct);
        await Expected(Cast.Huda).MarkNotNeededAsync(new NotNeededForm { Expected = KeyOf(items[1]), Reason = "Cut" }, Ct);

        Assert.Equal(new ExpectedProgress(1, 2), (await RowAsync(Cast.TaskId)).Expected);
        Assert.Equal(new ExpectedProgress(0, 0), (await RowAsync(bare)).Expected);
        MyTasks mine = await Cast.Workspace.Server.Api<IMyWorkService>(Cast.Huda.Browser).GetMyTasksAsync(new MyTasksQuery(), Ct);
        Assert.Equal(new ExpectedProgress(1, 2), Assert.Single(mine.YourMove).Task.Expected);
    }

    [Fact]
    public async Task A_changed_count_reaches_whoever_watches_the_project_and_the_assignees_My_Tasks()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Huda.Id);
        ChangeSignal onProject = new();
        ChangeSignal onMyTasks = new();
        await using IAsyncDisposable projectWatch = await Cast.Workspace.Server.ChangeFeed(Cast.Lina.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, Cast.ProjectId), onProject.SignalAsync);
        await using IAsyncDisposable myTasksWatch = await Cast.Workspace.Server.ChangeFeed(Cast.Huda.Browser).WatchAsync(new LiveItem(LiveItemKind.MyWork, Cast.Huda.Id), onMyTasks.SignalAsync);

        long item = 0;
        await onProject.HearAsync(() => onMyTasks.HearAsync(async () => item = await ExpectAsync("Hero")));
        await onProject.HearAsync(() => onMyTasks.HearAsync(() => Expected(Cast.Huda).HandOverAsync(new HandOverForm(KeyOf(item)), Ct)));

        Assert.True((await RowAsync(Cast.TaskId)).Expected.IsComplete);
    }

    [Fact]
    public async Task The_filter_finds_what_is_missing_and_what_is_all_delivered_open_and_completed()
    {
        await Cast.Mona.AssignAsync(Cast.TaskId, Cast.Mona.Id);
        long bare = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Bare");
        long lacking = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Fell short");
        long whole = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Whole");
        long unneeded = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Not needed");
        await ExpectAsync("Hero");
        await DeliverAsync(lacking, "Hero");
        await ExpectAsync("Video", lacking);
        await DeliverAsync(whole, "Hero");
        await MarkNotNeededAsync(whole, "Video");
        await MarkNotNeededAsync(unneeded, "Hero");
        foreach (long closed in new[] { lacking, whole })
            await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = closed, Status = WorkStatus.Done }, Ct);

        foreach (Func<FilterGroup, Task<long[]>> findAsync in new[] { InProjectAsync, InSearchAsync })
        {
            Assert.Equal([Cast.TaskId, lacking], await findAsync(Asking(ExpectedOutcome.SomeMissing)));
            Assert.Equal([whole], await findAsync(Asking(ExpectedOutcome.AllDelivered)));
            Assert.Equal([Cast.TaskId, lacking, whole], await findAsync(Asking(ExpectedOutcome.SomeMissing, ExpectedOutcome.AllDelivered)));
            Assert.Equal([bare, whole, unneeded], await findAsync(Not(ExpectedOutcome.SomeMissing)));
        }
    }

    private static IExpectedDeliverableService Expected(TestWorkspace.Member member) => member.Server.Api<IExpectedDeliverableService>(member.Browser);

    private ExpectedDeliverableKey KeyOf(long id) => new(Cast.TaskId, id);

    private static FilterGroup Asking(params ExpectedOutcome[] outcomes) =>
        new() { Conditions = [new FilterCondition { Field = FilterField.ExpectedDeliverables, Operator = FilterOperator.Is, Values = outcomes.Select(outcome => outcome.ToString()).ToList() }] };

    private static FilterGroup Not(ExpectedOutcome outcome) => new() { Conditions = [Asking(outcome).Conditions[0].With(FilterOperator.IsNot)] };

    private async Task<long[]> InProjectAsync(FilterGroup filter) =>
        (await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId, Where = filter }, Ct)).Sections.SelectMany(section => section.Tasks).Select(task => task.Id).Order().ToArray();

    private async Task<long[]> InSearchAsync(FilterGroup filter)
    {
        FilterCondition inProject = new() { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{Cast.ProjectId}"] };
        SearchForm form = new() { Where = new FilterGroup { Conditions = [.. filter.Conditions, inProject] } };
        return (await Cast.Workspace.Server.Api<ISearchService>(Cast.Mona.Browser).SearchAsync(form, Ct)).Tasks.Items.Select(task => task.Id).Order().ToArray();
    }

    private async Task DeliverAsync(long taskId, string name) =>
        await Expected(Cast.Mona).HandOverAsync(new HandOverForm(new ExpectedDeliverableKey(taskId, await ExpectAsync(name, taskId))), Ct);

    private async Task MarkNotNeededAsync(long taskId, string name) =>
        await Expected(Cast.Mona).MarkNotNeededAsync(new NotNeededForm { Expected = new ExpectedDeliverableKey(taskId, await ExpectAsync(name, taskId)), Reason = "Cut" }, Ct);

    private Task<long> ExpectAsync(string name) => ExpectAsync(name, Cast.TaskId);

    private async Task<long> ExpectAsync(string name, long taskId)
    {
        await Expected(Cast.Mona).SaveAsync(new ExpectedDeliverableForm { TaskId = taskId, Name = name }, Ct);
        return (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Expected.Items[^1].Id;
    }

    private async Task<TaskRow> RowAsync(long taskId) =>
        (await Cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = Cast.ProjectId }, Ct)).Sections.SelectMany(section => section.Tasks).Single(task => task.Id == taskId);
}
