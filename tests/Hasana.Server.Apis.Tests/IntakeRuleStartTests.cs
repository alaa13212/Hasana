using Hasana.Application.Intake;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which changes start the Rules of a team's Intake.</summary>
public sealed class IntakeRuleStartTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    [Fact]
    public async Task Each_way_a_task_lands_starts_the_rules_for_that_way_and_for_any()
    {
        foreach (RuleTriggerChoice landing in RuleHolder.LANDINGS)
            await MakeAsync(landing.ToString(), RuleCast.Lands(landing));

        long task = await Rules.LandAsync("Sketch");
        Assert.Equal(["Any", "Assigned"], await Rules.TakeWaitingAsync());

        await Cast.Dina.AssignAsync(task, Cast.Mona.Id);
        Assert.Empty(await Rules.TakeWaitingAsync());

        await Cast.Mona.ReturnAsync(task, "Too busy");
        Assert.Equal(["Any", "Returned"], await Rules.TakeWaitingAsync());

        IIntakeService intake = Cast.Workspace.Server.Api<IIntakeService>(Cast.Lina.Browser);
        await intake.ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = Cast.StudioId }, Ct);
        Assert.Empty(await Rules.TakeWaitingAsync());

        await intake.ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = Cast.ArtId }, Ct);
        Assert.Equal(["Any", "Forwarded"], await Rules.TakeWaitingAsync());

        await intake.ForwardAsync(new SendToTeamForm { TaskId = task, TeamId = Cast.StudioId }, Ct);
        await Cast.Lina.AssignAsync(task, Cast.Lina.Id);
        await Cast.Lina.HandOffAsync(task, Cast.ArtId);
        Assert.Equal(["Any", "HandedOff"], await Rules.TakeWaitingAsync());

        FormCast forms = new(Cast);
        await forms.SendAsync((Cast.Omar, await forms.OpenAsync(), "Banner"));
        Assert.Equal(["Any", "ByForm"], await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_landing_in_the_Intake_of_a_team_below_or_above_starts_nothing()
    {
        await MakeAsync("Art", RuleCast.Lands());
        long inking = await Cast.Workspace.CreateTeamAsync("Inking", Cast.ArtId);
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Ink");

        await Cast.Mona.AssignTeamAsync(task, inking);
        await Cast.Mona.AssignTeamAsync(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Reel"), Cast.StudioId);

        Assert.Empty(await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_field_a_Tag_and_the_Requested_date_start_the_rules_only_while_the_task_waits()
    {
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes", Kind = CustomFieldKind.Text }, Ct);
        long urgent = await Rules.AddTagToProjectAsync("Urgent");
        await MakeAsync("Field", new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, FieldId = notes });
        await MakeAsync("Tag", new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = urgent });
        await MakeAsync("Date", new RuleTriggerForm { Kind = RuleTriggerKind.DateChanged, Date = RuleDate.Requested });
        long task = await Rules.LandAsync("Sketch");

        await ChangeAllAsync("First", 1);
        Assert.Equal(["Field", "Tag", "Date"], await Rules.TakeWaitingAsync());

        await Cast.Dina.AssignAsync(task, Cast.Mona.Id);
        await Cast.Mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = task, TagId = urgent }, Ct);
        await ChangeAllAsync("Second", 2);
        Assert.Empty(await Rules.TakeWaitingAsync());

        async Task ChangeAllAsync(string text, int days)
        {
            await Cast.Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = task, FieldId = notes, Text = text }, Ct);
            await Cast.Mona.Tags.AddTagAsync(new AddTagForm { TaskId = task, TagId = urgent }, Ct);
            await Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = task, Date = DateOnly.FromDateTime(HasanaServer.START.Date).AddDays(days) }, Ct);
        }
    }

    [Fact]
    public async Task Project_rules_run_before_the_rules_of_the_Intake()
    {
        await MakeAsync("Of the Intake", RuleCast.Lands());
        await Rules.MakeAsync(("Of the project", RuleCast.Lands()), RuleCast.Say("Hello"));

        await Rules.LandAsync("Sketch");

        Assert.Equal(["Of the project", "Of the Intake"], await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_subtask_that_lands_is_left_alone_until_the_switch_is_on()
    {
        await MakeAsync("Whole tasks", RuleCast.Lands());
        RuleForm wide = Rules.InIntake(("Subtasks too", RuleCast.Lands()), RuleCast.AssignTo(Cast.Dina));
        wide.CanRunOnSubtasks = true;
        await Rules.MakeAsync(Cast.Dina, wide);
        long parent = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long subtask = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Ink" }, Ct);

        await Cast.Mona.AssignTeamAsync(subtask, Cast.ArtId);

        Assert.Equal(["Subtasks too"], await Rules.TakeWaitingAsync());
    }

    private Task<long> MakeAsync(string name, RuleTriggerForm trigger) => Rules.MakeInIntakeAsync((name, trigger), RuleCast.Say("Hello"));
}
