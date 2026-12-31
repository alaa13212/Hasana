using Hasana.Application.Forms;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Activity;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>Whom a Rule assigns a task to, and whose Intake it waits in otherwise.</summary>
public sealed class RuleAssignTests(PostgresContainer postgres) : RuleActionTestsBase(postgres)
{
    [Fact]
    public async Task A_person_of_the_owning_team_is_assigned_and_one_of_another_team_is_suggested_in_its_Intake()
    {
        await Rules.MakeAsync(("To Dina", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));
        await Rules.MakeAsync(("To Lina", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.AssignTo(Cast.Lina));

        long task = await AddAsync("Sketch");
        Assert.Equal(("Dina Saleh", "Art", null), await PlaceAsync(task));

        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();
        Assert.Equal((null, "Studio", "Lina Farouk"), await PlaceAsync(task));
    }

    [Fact]
    public async Task Whoever_assigned_the_task_last_still_did_after_a_Rule_assigns_it()
    {
        await Rules.MakeAsync(("To Dina", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.AssignTo(Cast.Dina));
        long task = await AddAsync("Sketch");
        await Cast.Dina.AssignAsync(task, Cast.Mona.Id);

        await Rules.StartAsync(task);

        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        TaskItem moved = await db.Tasks.SingleAsync(item => item.Id == task, Ct);
        Assert.Equal((Cast.Dina.Id, Cast.Dina.Id), (moved.AssigneeId, moved.LastAssignedById));
    }

    [Fact]
    public async Task A_team_gets_the_task_in_its_Intake()
    {
        await Rules.MakeAsync(("To Studio", RuleCast.Added), RuleCast.SendTo(Cast.StudioId));

        long task = await AddAsync("Sketch");

        Assert.Equal((null, "Studio", null), await PlaceAsync(task));
        IReadOnlyList<IntakeGroup> waiting = await Cast.Workspace.Server.Api<IIntakeService>(Cast.Lina.Browser).GetIntakeAsync(new IntakeQuery { TeamId = Cast.StudioId }, Ct);
        Assert.Equal(task, Assert.Single(waiting.SelectMany(group => group.Tasks)).Id);
    }

    [Fact]
    public async Task A_team_that_takes_work_only_through_its_forms_gets_the_task_of_a_Rule_without_one()
    {
        FormCast forms = new(Cast);
        await forms.Of(Cast.Dina).SetOfferedAsync(new FormOfferForm { FormId = await forms.OpenAsync(), IsOffered = true }, Ct);
        await Cast.Sami.Teams.ChangePoliciesAsync(new TeamPoliciesForm { TeamId = Cast.ArtId, IsFormRequired = true, DispatcherIds = null }, Ct);
        long desk = await Cast.Lina.CreateProjectAsync("Studio desk", Cast.StudioId);
        await Rules.MakeAsync(Cast.Lina, new RuleForm { Holder = RuleHolder.OfProject(desk), Name = "To Art", Trigger = RuleCast.Added, Actions = [RuleCast.SendTo(Cast.ArtId)] });

        long task = await Cast.Lina.QuickAddAsync(desk, "Sketch");
        await Rules.RunAsync();

        Assert.Equal((null, "Art", null), await PlaceAsync(task));
    }

    [Fact]
    public async Task A_lead_only_team_gets_its_own_people_as_suggestions_and_other_teams_get_its_tasks()
    {
        await Cast.Workspace.MakeLeadOnlyAsync(Cast.ArtId);
        await Rules.MakeAsync(("To Studio", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.SendTo(Cast.StudioId));
        long sent = await AddAsync("Ink");
        await Rules.MakeAsync(("To Dina", RuleCast.Added), RuleCast.AssignTo(Cast.Dina));
        long suggested = await AddAsync("Sketch");

        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sent, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();

        Assert.Equal((null, "Art", "Dina Saleh"), await PlaceAsync(suggested));
        Assert.Equal((null, "Studio", null), await PlaceAsync(sent));
    }

    [Fact]
    public async Task Sending_a_task_on_is_no_Hand_off_and_makes_its_creator_the_Requester_also_a_deactivated_one()
    {
        long task = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Sketch");
        await Rules.MakeAsync(Cast.Sami, new RuleForm { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = "To Studio", Trigger = RuleCast.Gets(WorkStatus.InProgress), Actions = [RuleCast.SendTo(Cast.StudioId)] });
        await Cast.Workspace.Server.Api<IPersonService>(Cast.Workspace.Admin.Browser).DeactivateAsync(Cast.Mona.Id, Ct);

        await Cast.Sami.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();

        TaskDetail sent = await Cast.Sami.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Studio", "Mona Al-Saud", null), (sent.AssigneeTeam!.Name, sent.Requester!.Name, sent.RequestChain));
        Assert.DoesNotContain(await Rules.HistoryAsync(Cast.Sami, task), entry => entry.Kind == ActivityKind.HandedOff);
    }

    [Fact]
    public async Task A_task_with_a_Requester_keeps_them()
    {
        long task = await Cast.Sami.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignTeamAsync(task, Cast.ArtId);
        string requester = (await Cast.Mona.Tasks.GetTaskAsync(task, Ct)).Requester!.Name;
        await Rules.MakeAsync(("To Studio", RuleCast.Gets(WorkStatus.InProgress)), RuleCast.SendTo(Cast.StudioId));

        await Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = task, Status = WorkStatus.InProgress }, Ct);
        await Rules.RunAsync();

        TaskDetail sent = await Cast.Mona.Tasks.GetTaskAsync(task, Ct);
        Assert.Equal(("Studio", requester, null), (sent.AssigneeTeam!.Name, sent.Requester!.Name, sent.RequestChain));
    }

    [Fact]
    public async Task A_person_who_is_in_no_team_any_more_or_whose_task_is_closed_is_skipped_with_the_reason()
    {
        long toDina = await Rules.MakeAsync(("To Dina", RuleCast.Added), RuleCast.AssignTo(Cast.Dina), RuleCast.Set(WorkStatus.Done), RuleCast.SendTo(Cast.StudioId));
        await Cast.Workspace.Admin.Teams.RemoveMemberAsync(Cast.ArtId, Cast.Dina.Id, Ct);

        await AddAsync("Sketch");

        Assert.Equal([Refusal.AssigneeNotInTeam, null, Refusal.ClosedTaskNotSentToTeam], await Rules.SkippedAsync(toDina));
    }

    [Fact]
    public async Task The_builder_is_told_where_each_person_s_task_goes()
    {
        RuleChoices choices = await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct);

        Assert.Equal(new RuleAssignee(Cast.Dina.Id, "Art", IsDirect: true), choices.Assignees.Single(assignee => assignee.PersonId == Cast.Dina.Id));
        Assert.Equal(new RuleAssignee(Cast.Lina.Id, "Studio", IsDirect: false), choices.Assignees.Single(assignee => assignee.PersonId == Cast.Lina.Id));
        Assert.DoesNotContain(choices.Assignees, assignee => assignee.PersonId == Cast.Omar.Id);
        Assert.Contains(choices.People, person => person.Id == Cast.Omar.Id);

        await Cast.Workspace.MakeLeadOnlyAsync(Cast.ArtId);
        choices = await Rules.Of(Cast.Mona).GetRuleChoicesAsync(Cast.ProjectId, null, Ct);
        Assert.False(choices.Assignees.Single(assignee => assignee.PersonId == Cast.Dina.Id).IsDirect);
    }

    [Fact]
    public async Task A_rule_cannot_be_saved_for_someone_unknown_or_for_both_a_person_and_a_team()
    {
        await RefusedAsync(Refusal.UnknownPerson, new RuleActionForm { Kind = RuleActionKind.Assign, PersonId = TestWorkspace.UNKNOWN_ID });
        await RefusedAsync(Refusal.UnknownTeam, RuleCast.SendTo(TestWorkspace.UNKNOWN_ID));
        await RefusedAsync(Refusal.IncompleteRule, new RuleActionForm { Kind = RuleActionKind.Assign });
        await RefusedAsync(Refusal.IncompleteRule, new RuleActionForm { Kind = RuleActionKind.Assign, PersonId = Cast.Dina.Id, TeamId = Cast.ArtId });
    }

    private Task RefusedAsync(Refusal expected, RuleActionForm action) => TestWorkspace.AssertRefusedAsync(expected, () => Rules.MakeAsync(("Refused", RuleCast.Added), action));

    private async Task<(string? Assignee, string? Team, string? Suggested)> PlaceAsync(long taskId)
    {
        TaskDetail task = await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct);
        return (task.Assignee?.Name, task.AssigneeTeam?.Name, task.SuggestedAssignee?.Name);
    }
}
