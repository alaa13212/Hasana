using Hasana.Application.Activity;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>Adding several tasks or subtasks at once.</summary>
public sealed class PastedTaskTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly DateOnly TODAY = new(2026, 12, 14);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private long _section;
    private long _first;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, TODAY);
        _section = await _cast.Mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _cast.ProjectId, Name = "Ink" }, Ct);
        _first = await _cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, SectionId = _section, Name = "Outline" });
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task As_many_tasks_as_the_limit_follow_the_last_of_their_section_in_the_order_given()
    {
        string[] names = Enumerable.Range(1, TaskNamesFormBase.MAX_TASKS).Select(number => $"Task {number}").ToArray();

        IReadOnlyList<long> ids = await AddAsync(_cast.Mona, names.Select(name => $" {name} "));
        await _cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = _cast.ProjectId, SectionId = _section, Name = "Last" });

        IReadOnlyList<TaskRow> rows = await SectionAsync();
        Assert.Equal(["Outline", .. names, "Last"], rows.Select(row => row.Name));
        Assert.Equal(ids, rows.Skip(1).SkipLast(1).Select(row => row.Id));
    }

    [Fact]
    public async Task One_name_refused_too_many_of_them_or_no_right_adds_nothing()
    {
        IEnumerable<string> tooMany = Enumerable.Repeat("Shade", TaskNamesFormBase.MAX_TASKS + 1).ToList();
        string tooLong = new('x', TaskItem.MAX_NAME_LENGTH + 1);

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyTaskLines, () => AddAsync(_cast.Mona, tooMany));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidTaskLine, () => AddAsync(_cast.Mona, ["Shade", tooLong]));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidTaskLine, () => AddAsync(_cast.Mona, ["Shade", " "]));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTaskName, () => AddAsync(_cast.Mona, []));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AddAsync(_cast.Omar, ["Shade", "Colour"]));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyTaskLines, () => AddSubtasksAsync(_cast.Mona, tooMany));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidTaskLine, () => AddSubtasksAsync(_cast.Mona, ["Shade", tooLong]));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => AddSubtasksAsync(_cast.Omar, ["Shade", "Colour"]));

        Assert.Equal(["Outline"], (await SectionAsync()).Select(row => row.Name));
        Assert.Empty((await _cast.Mona.Tasks.GetTaskAsync(_first, Ct)).Subtasks);
    }

    [Fact]
    public async Task Tasks_added_to_a_day_are_all_the_callers_own_due_then_and_tell_nobody()
    {
        IReadOnlyList<long> ids = await AddOwnAsync(["Shade", "Colour"]);

        foreach (long id in ids)
        {
            TaskDetail task = await _cast.Mona.Tasks.GetTaskAsync(id, Ct);
            Assert.Equal((_cast.Mona.Id, TODAY), (task.Assignee?.Id, task.DueDate));
            Assert.Equal([ActivityKind.Created, ActivityKind.Assigned], (await HistoryAsync(id)).Select(entry => entry.Kind));
        }

        Assert.Equal(0, await _cast.Workspace.ToldAsync(_cast.Mona, NoticeKind.Assigned));
    }

    [Fact]
    public async Task None_is_added_to_a_day_by_whoever_may_not_assign_themselves()
    {
        await _cast.Sami.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = _cast.ArtId, IsLeadOnly = true, DispatcherIds = null }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.AssignmentNotAllowed, () => AddOwnAsync(["Shade", "Colour"]));

        Assert.Equal(["Outline"], (await SectionAsync()).Select(row => row.Name));
    }

    [Fact]
    public async Task The_rules_start_for_each_task()
    {
        RuleCast rules = new(_cast);
        await rules.MakeAsync(("Start", new RuleTriggerForm { Kind = RuleTriggerKind.AddedToProject }), RuleCast.Set(WorkStatus.InProgress));

        await AddAsync(_cast.Mona, ["Shade", "Colour", "Letter"]);

        Assert.Equal(["Start", "Start", "Start"], await rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task Subtasks_follow_the_last_one_in_the_order_given_each_in_the_history_of_the_task()
    {
        await _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _first, Name = "Hands" }, Ct);

        IReadOnlyList<long> ids = await AddSubtasksAsync(_cast.Mona, ["Face ", "Cape", "Boots"]);

        TaskDetail task = await _cast.Mona.Tasks.GetTaskAsync(_first, Ct);
        Assert.Equal(["Hands", "Face", "Cape", "Boots"], task.Subtasks.Select(subtask => subtask.Name));
        Assert.Equal(ids, task.Subtasks.Skip(1).Select(subtask => subtask.Id));
        Assert.Equal(["Hands", "Face", "Cape", "Boots"], (await HistoryAsync(_first)).Where(entry => entry.Kind == ActivityKind.SubtaskAdded).Select(entry => entry.To));
    }

    private Task<IReadOnlyList<long>> AddAsync(TestWorkspace.Member maker, IEnumerable<string> names) =>
        maker.Tasks.QuickAddManyAsync(new QuickAddManyForm { ProjectId = _cast.ProjectId, SectionId = _section, Names = names.ToList() }, Ct);

    /// <summary>Has Mona add tasks that are theirs from the start, due today.</summary>
    private Task<IReadOnlyList<long>> AddOwnAsync(List<string> names) =>
        _cast.Mona.Tasks.QuickAddManyAsync(new QuickAddManyForm { ProjectId = _cast.ProjectId, SectionId = _section, OwnDueDate = TODAY, Names = names }, Ct);

    private Task<IReadOnlyList<long>> AddSubtasksAsync(TestWorkspace.Member maker, IEnumerable<string> names) =>
        maker.Tasks.AddSubtasksAsync(new NewSubtasksForm { ParentId = _first, Names = names.ToList() }, Ct);

    private async Task<IReadOnlyList<TaskRow>> SectionAsync() =>
        (await _cast.Mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _cast.ProjectId }, Ct)).Sections.Single(section => section.Id == _section).Tasks;

    private async Task<IEnumerable<ActivityView>> HistoryAsync(long taskId) =>
        (await _cast.Workspace.Server.Api<ITaskActivityService>(_cast.Mona.Browser).GetActivityAsync(taskId, Ct)).Reverse();
}
