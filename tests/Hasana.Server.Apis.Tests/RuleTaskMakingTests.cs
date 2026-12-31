using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.People;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>The subtasks and separate tasks a Rule makes. The cast starts on Tuesday 8 December 2026 and works from Sunday to Thursday.</summary>
public sealed class RuleTaskMakingTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task Subtasks_are_added_in_order_each_given_and_dated_as_the_rule_says()
    {
        await Rules.MakeAsync(("Split", RuleCast.Added), RuleCast.AddSubtasks(
            new RuleNewTaskForm { Name = "Test: {task}", PersonId = Cast.Dina.Id, Due = new RuleDay(3, RuleDayUnit.WorkingDays) },
            new RuleNewTaskForm { Name = "Ask Studio", PersonId = Cast.Lina.Id, Due = new RuleDay(2, RuleDayUnit.Days) },
            new RuleNewTaskForm { Name = "Publish" }));

        long task = await AddAsync("Vendor price list");
        await Cast.Mona.RenameAsync(task, "Renamed");

        IReadOnlyList<TaskRow> subtasks = (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Subtasks;
        Assert.Equal(["Test: Vendor price list", "Ask Studio", "Publish"], subtasks.Select(subtask => subtask.Name));
        TaskDetail test = await Cast.Mona.Tasks.GetTaskAsync(subtasks[0].Id, Ct);
        Assert.Equal(("Dina Saleh", Day(13), null), (test.Assignee!.Name, test.DueDate, test.Requester));
        TaskDetail asked = await Cast.Mona.Tasks.GetTaskAsync(subtasks[1].Id, Ct);
        Assert.Equal((null, "Studio", "Lina Farouk", "Mona Al-Saud"), (asked.Assignee, asked.AssigneeTeam!.Name, asked.SuggestedAssignee!.Name, asked.Requester!.Name));
        Assert.Equal((null, Day(10)), (asked.DueDate, asked.RequestedDate));
        Assert.Equal((null, null), (subtasks[2].Assignee, subtasks[2].DueDate));
        Assert.Equal(3, (await Rules.HistoryAsync(Cast.Mona, task)).Count(entry => entry.Kind == ActivityKind.SubtaskAdded && entry.Actor.Kind == ActorKind.Rule));
        Assert.Single(await Rules.InboxAsync(Cast.Dina, subtasks[0].Id));
    }

    [Fact]
    public async Task In_a_team_where_only_leads_assign_a_made_task_waits_in_the_Intake_with_the_person_suggested()
    {
        await Cast.Workspace.MakeLeadOnlyAsync(Cast.ArtId);
        RuleNewTaskForm test = new() { Name = "Test", PersonId = Cast.Dina.Id, Due = new RuleDay(1, RuleDayUnit.Days) };
        await Rules.MakeAsync(("Test it", RuleCast.Added), RuleCast.AddSubtasks(test, test), RuleCast.CreateIn(Cast.ProjectId, test));

        long source = await AddAsync("Sketch");

        IReadOnlyList<TaskRow> subtasks = (await Cast.Mona.Tasks.GetTaskAsync(source, Ct)).Subtasks;
        Assert.Equal(2, subtasks.Count);
        foreach (TaskDetail made in new[] { await Cast.Mona.Tasks.GetTaskAsync(subtasks[0].Id, Ct), await Cast.Mona.Tasks.GetTaskAsync(subtasks[1].Id, Ct), await MadeAsync(source) })
        {
            Assert.Equal((null, "Art", "Dina Saleh", "Mona Al-Saud"), (made.Assignee, made.AssigneeTeam!.Name, made.SuggestedAssignee!.Name, made.Requester!.Name));
            Assert.Equal((Day(9), true), (made.DueDate, made.Followers.Any(person => person.Id == Cast.Mona.Id)));
        }
    }

    [Fact]
    public async Task No_subtask_is_added_when_one_of_them_names_somebody_who_is_gone()
    {
        long rule = await Rules.MakeAsync(("Split", RuleCast.Added), RuleCast.AddSubtasks(new RuleNewTaskForm { Name = "Draw" }, new RuleNewTaskForm { Name = "Test", PersonId = Cast.Dina.Id }));
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Dina.Id, Ct);

        long task = await AddAsync("Sketch");

        Assert.Equal([Refusal.UnknownPerson], await Rules.SkippedAsync(rule));
        Assert.Empty((await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Subtasks);
    }

    [Fact]
    public async Task A_separate_task_has_the_rule_as_its_creator_the_creator_as_Requester_and_both_are_related()
    {
        long testing = await Cast.Mona.CreateProjectAsync("Testing", Cast.ArtId);
        long section = await Rules.AddSectionAsync("To test", testing);
        RuleActionForm action = RuleCast.CreateIn(testing, new RuleNewTaskForm { Name = "Test: {task}", PersonId = Cast.Dina.Id, Due = new RuleDay(1, RuleDayUnit.Days) });
        action.SectionId = section;
        await Rules.MakeAsync(("Test it", RuleCast.Added), action);

        long source = await AddAsync("Vendor price list");

        TaskDetail made = await MadeAsync(source);
        Assert.Equal(("Test: Vendor price list", "To test", "Dina Saleh", Day(9)), (made.Name, Assert.Single(made.Homes).SectionName, made.Assignee!.Name, made.DueDate));
        Assert.Equal(("Mona Al-Saud", string.Empty), (made.Requester!.Name, made.Description));
        Assert.Contains(made.Followers, person => person.Id == Cast.Mona.Id);
        Assert.Equal(source, Assert.Single(made.RelatedTasks!.Items).Id);
        Assert.Equal((ActorKind.Rule, "Test it"), (await Rules.HistoryAsync(Cast.Mona, made.Id)).Where(entry => entry.Kind == ActivityKind.Created).Select(entry => (entry.Actor.Kind, entry.Actor.Name)).Single());
    }

    [Fact]
    public async Task The_Requester_of_the_task_comes_before_its_creator_and_a_task_nobody_asked_for_passes_on_none()
    {
        await Rules.MakeAsync(("Test it", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.CreateIn(Cast.ProjectId, new RuleNewTaskForm { Name = "Test", TeamId = Cast.StudioId }));
        long requested = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Sami.AssignTeamAsync(requested, Cast.ArtId);
        string requester = (await Cast.Mona.Tasks.GetTaskAsync(requested, Ct)).Requester!.Name;
        long outside = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "From outside");
        await using (HasanaDbContext db = Cast.Workspace.OpenDatabase())
        {
            await db.TaskActivities.Where(entry => entry.TaskId == outside && entry.Kind == ActivityKind.Created)
                .ExecuteUpdateAsync(setters => setters.SetProperty(entry => entry.ActorId, (long?)null).SetProperty(entry => entry.ActorKind, ActorKind.Hasana), Ct);
        }

        await Rules.StartAsync(requested);
        await Rules.StartAsync(outside);

        Assert.Equal(requester, (await MadeAsync(requested)).Requester!.Name);
        TaskDetail unasked = await MadeAsync(outside);
        Assert.Equal(("Studio", null), (unasked.AssigneeTeam!.Name, unasked.Requester));
    }

    [Fact]
    public async Task Who_may_not_read_the_other_task_sees_a_private_one()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Rules.MakeAsync(("Test it", RuleCast.Added), RuleCast.CreateIn(secret, new RuleNewTaskForm { Name = "Test" }));

        long source = await AddAsync("Sketch");

        Assert.True(Assert.Single((await Cast.Omar.Tasks.GetTaskAsync(source, Ct)).RelatedTasks!.Items).IsPrivate);
    }

    [Fact]
    public async Task A_made_task_sets_off_other_rules_only_where_their_switch_allows_and_never_the_same_one_again()
    {
        long self = await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "Copy",
            Trigger = RuleCast.Added,
            CanBeSetOffByRules = true,
            Actions = [RuleCast.CreateIn(Cast.ProjectId, new RuleNewTaskForm { Name = "Copy of {task}" })],
        });
        await Rules.MakeAsync(Cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = "Open", Trigger = RuleCast.Added, CanBeSetOffByRules = true, Actions = [RuleCast.Set(WorkStatus.InProgress)] });
        await Rules.MakeAsync(("Closed", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));

        TaskDetail made = await MadeAsync(await AddAsync("Sketch"));

        Assert.Equal(("Copy of Sketch", WorkStatus.InProgress, null), (made.Name, made.Status, made.Assignee));
        Assert.Equal(1, (await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = self }, Ct)).Total);
    }

    [Fact]
    public async Task New_tasks_need_a_name_one_assignee_at_most_and_stay_within_the_limit()
    {
        await IncompleteAsync(RuleCast.AddSubtasks());
        await IncompleteAsync(RuleCast.AddSubtasks(new RuleNewTaskForm { Name = " " }));
        await IncompleteAsync(RuleCast.AddSubtasks(new RuleNewTaskForm { Name = "Test", PersonId = Cast.Dina.Id, TeamId = Cast.ArtId }));
        await IncompleteAsync(RuleCast.AddSubtasks(new RuleNewTaskForm { Name = "Test", Due = new RuleDay(-1, RuleDayUnit.Days) }));
        await IncompleteAsync(RuleCast.AddSubtasks(Enumerable.Range(0, RuleNewTasks.MAX_COUNT + 1).Select(_ => new RuleNewTaskForm { Name = "Test" }).ToArray()));
        await IncompleteAsync(new RuleActionForm { Kind = RuleActionKind.CreateTask, ProjectId = Cast.ProjectId, NewTasks = [new RuleNewTaskForm { Name = "One" }, new RuleNewTaskForm { Name = "Two" }] });
    }

    [Fact]
    public async Task An_action_a_rule_may_not_take_is_refused()
    {
        Assert.Equal(
            ["MoveToSection", "SetStatus", "Assign", "AddComment", "AddFollowers", "SetField", "ClearField", "AddTag", "RemoveTag", "SetDate", "ClearDate", "AddToProject", "RemoveFromProject", "AddSubtasks", "CreateTask", "Forward", "AskRequester", "MoveToMySection", "MoveToRecent", "AddExpected"],
            Enum.GetNames<RuleActionKind>());
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleStepNotAllowed, () => Rules.MakeAsync(("Make", RuleCast.Added), new RuleActionForm { Kind = (RuleActionKind)99 }));
        await IncompleteAsync(RuleCast.Set(WorkStatus.Rejected));
    }

    private static DateOnly Day(int day) => new(2026, 12, day);

    private Task IncompleteAsync(RuleActionForm action) => TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => Rules.MakeAsync(("Make", RuleCast.Added), action));

    /// <summary>The one task related to <paramref name="sourceId" />.</summary>
    private async Task<TaskDetail> MadeAsync(long sourceId) =>
        await Cast.Mona.Tasks.GetTaskAsync(Assert.Single((await Cast.Mona.Tasks.GetTaskAsync(sourceId, Ct)).RelatedTasks!.Items).Id!.Value, Ct);
}
