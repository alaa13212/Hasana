using Hasana.Application.Intake;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>Which changes of a task's assignee, fields, Tags and dates start a project's Rules.</summary>
public sealed class RuleTriggerTests(PostgresContainer postgres) : RuleStartTestsBase(postgres)
{
    private static readonly DateOnly MONDAY = new(2026, 12, 14);
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);

    [Fact]
    public async Task An_assignment_starts_the_rules_for_the_person_and_the_team_it_reaches()
    {
        await MakeAsync("Anyone", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson });
        await MakeAsync("Mona", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Chosen, PersonId = Cast.Mona.Id });
        await MakeAsync("Any team", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToTeam });
        await MakeAsync("Art", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToTeam, Choice = RuleTriggerChoice.Chosen, TeamId = Cast.ArtId });
        await MakeAsync("Studio", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToTeam, Choice = RuleTriggerChoice.Chosen, TeamId = Cast.StudioId });

        await Cast.Sami.AssignAsync(SketchId, Cast.Mona.Id);
        Assert.Equal(["Anyone", "Mona", "Any team", "Art"], await Rules.TakeWaitingAsync());

        await Cast.Sami.AssignAsync(SketchId, Cast.Mona.Id);
        Assert.Empty(await Rules.TakeWaitingAsync());

        await Cast.Sami.AssignAsync(SketchId, Cast.Dina.Id);
        Assert.Equal(["Anyone"], await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_task_starts_the_intake_rules_each_time_it_lands_in_an_intake()
    {
        await MakeAsync("Any Intake", new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake });
        await MakeAsync("Art Intake", new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake, Choice = RuleTriggerChoice.Chosen, TeamId = Cast.ArtId });
        await MakeAsync("Studio Intake", new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake, Choice = RuleTriggerChoice.Chosen, TeamId = Cast.StudioId });
        IIntakeService intake = Cast.Workspace.Server.Api<IIntakeService>(Cast.Dina.Browser);

        await Cast.Mona.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = SketchId, TeamId = Cast.ArtId }, Ct);
        Assert.Equal(["Any Intake", "Art Intake"], await Rules.TakeWaitingAsync());

        await intake.ForwardAsync(new SendToTeamForm { TaskId = SketchId, TeamId = Cast.StudioId }, Ct);
        Assert.Equal(["Any Intake", "Studio Intake"], await Rules.TakeWaitingAsync());

        await Cast.Lina.AssignAsync(SketchId, Cast.Lina.Id);
        Assert.Empty(await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_field_starts_the_rules_for_what_its_value_does()
    {
        (long size, long small, long large) = await AddSizeAsync();
        long notes = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Notes" }, Ct);
        await MakeAsync("Any", FieldIs(size, RuleTriggerChoice.Any));
        await MakeAsync("Set", FieldIs(size, RuleTriggerChoice.Set));
        await MakeAsync("Changed", FieldIs(size, RuleTriggerChoice.Changed));
        await MakeAsync("Cleared", FieldIs(size, RuleTriggerChoice.Cleared));
        await MakeAsync("Large", new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, Choice = RuleTriggerChoice.Chosen, FieldId = size, OptionId = large });

        await Cast.Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = SketchId, FieldId = notes, Text = "Mind the hands" }, Ct);
        Assert.Empty(await Rules.TakeWaitingAsync());

        await SizeAsync(small);
        Assert.Equal(["Any", "Set"], await Rules.TakeWaitingAsync());
        await SizeAsync(small);
        Assert.Empty(await Rules.TakeWaitingAsync());
        await SizeAsync(large);
        Assert.Equal(["Any", "Changed", "Large"], await Rules.TakeWaitingAsync());
        await SizeAsync(null);
        Assert.Equal(["Any", "Cleared"], await Rules.TakeWaitingAsync());
        await SizeAsync(null);
        Assert.Empty(await Rules.TakeWaitingAsync());

        Task SizeAsync(long? optionId) => Cast.Mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = SketchId, FieldId = size, OptionId = optionId }, Ct);
    }

    [Fact]
    public async Task A_tag_added_or_removed_starts_the_rules_for_it_and_for_any()
    {
        long urgent = await TagAsync("Urgent");
        long calm = await TagAsync("Calm");
        await Cast.Mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = SketchId, TagId = calm }, Ct);
        await Cast.Mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = SketchId, TagId = urgent }, Ct);
        await MakeAsync("Any added", new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded });
        await MakeAsync("Urgent added", new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = urgent });
        await MakeAsync("Any removed", new RuleTriggerForm { Kind = RuleTriggerKind.TagRemoved });
        await MakeAsync("Urgent removed", new RuleTriggerForm { Kind = RuleTriggerKind.TagRemoved, Choice = RuleTriggerChoice.Chosen, TagId = urgent });

        await Cast.Mona.Tags.AddTagAsync(new AddTagForm { TaskId = SketchId, TagId = urgent }, Ct);
        Assert.Equal(["Any added", "Urgent added"], await Rules.TakeWaitingAsync());
        await Cast.Mona.Tags.AddTagAsync(new AddTagForm { TaskId = SketchId, TagId = calm }, Ct);
        Assert.Equal(["Any added"], await Rules.TakeWaitingAsync());
        await Cast.Mona.Tags.AddTagAsync(new AddTagForm { TaskId = SketchId, TagId = calm }, Ct);
        Assert.Empty(await Rules.TakeWaitingAsync());
        await Cast.Mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = SketchId, TagId = urgent }, Ct);
        Assert.Equal(["Any removed", "Urgent removed"], await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_date_starts_the_rules_for_what_happens_to_it()
    {
        await MakeAsync("Any due", DateIs(RuleDate.Due, RuleTriggerChoice.Any));
        await MakeAsync("Due set", DateIs(RuleDate.Due, RuleTriggerChoice.Set));
        await MakeAsync("Due changed", DateIs(RuleDate.Due, RuleTriggerChoice.Changed));
        await MakeAsync("Due cleared", DateIs(RuleDate.Due, RuleTriggerChoice.Cleared));
        await MakeAsync("Any start", DateIs(RuleDate.Start, RuleTriggerChoice.Any));
        await MakeAsync("Requested set", DateIs(RuleDate.Requested, RuleTriggerChoice.Set));
        await Cast.Sami.AssignAsync(SketchId, Cast.Mona.Id);

        await DueAsync(MONDAY);
        Assert.Equal(["Any due", "Due set"], await Rules.TakeWaitingAsync());
        await DueAsync(MONDAY);
        Assert.Empty(await Rules.TakeWaitingAsync());
        await DueAsync(TUESDAY);
        Assert.Equal(["Any due", "Due changed"], await Rules.TakeWaitingAsync());
        await DueAsync(null);
        Assert.Equal(["Any due", "Due cleared"], await Rules.TakeWaitingAsync());
        await Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = SketchId, Date = TUESDAY }, Ct);
        Assert.Equal(["Requested set"], await Rules.TakeWaitingAsync());
        await Cast.Mona.Tasks.SetRequestedDateAsync(new TaskDateForm { TaskId = SketchId, Date = TUESDAY }, Ct);
        Assert.Empty(await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task Several_values_changed_in_one_save_start_each_rule_once()
    {
        await Cast.Sami.AssignAsync(SketchId, Cast.Mona.Id);
        await MakeAsync("Any due", DateIs(RuleDate.Due, RuleTriggerChoice.Any));
        await MakeAsync("Any start", DateIs(RuleDate.Start, RuleTriggerChoice.Any));

        await Cast.Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = SketchId, Due = new DateUpdate(TUESDAY), Start = new DateUpdate(MONDAY) }, Ct);

        Assert.Equal(["Any due", "Any start"], (await Rules.TakeWaitingAsync()).Order());
    }

    [Fact]
    public async Task An_agent_a_shift_and_a_resumed_due_date_start_the_rules_for_a_changed_due_date()
    {
        await Cast.Sami.AssignAsync(SketchId, Cast.Mona.Id);
        await DueAsync(MONDAY);
        long after = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "After");
        await Cast.Sami.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = after, Due = new DateUpdate(TUESDAY), Start = new DateUpdate(TUESDAY) }, Ct);
        await Cast.Workspace.Server.Api<IDependencyService>(Cast.Mona.Browser).SetDependencyAsync(new DependencyForm { TaskId = after, OtherTaskId = SketchId }, Ct);
        await MakeAsync("Due changed", DateIs(RuleDate.Due, RuleTriggerChoice.Changed));
        AgentClientCalls.Connected connected = await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Sami.Browser);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        await agent.CallOkAsync("change_dates", new { dates = new { taskId = SketchId, due = new { date = "2026-12-16" } } });
        Assert.Equal(["Due changed", "Due changed"], await Rules.TakeWaitingAsync());

        await Cast.Mona.RequestApprovalAsync(SketchId, Cast.Sami);
        await Cast.Sami.Reviews.GiveVerdictAsync(new VerdictForm
        {
            TaskId = SketchId,
            DeliverableId = await Cast.Sami.FirstDeliverableIdAsync(SketchId),
            Round = 1,
            Verdict = Verdict.RequestChanges,
            Comment = "Look again",
        }, Ct);
        Assert.Contains("Due changed", await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task Undoing_an_assignment_or_a_date_starts_none()
    {
        await Cast.Sami.AssignAsync(SketchId, Cast.Mona.Id);
        await MakeAsync("Anyone", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson });
        await MakeAsync("Any due", DateIs(RuleDate.Due, RuleTriggerChoice.Any));

        AssignmentChangeResult assigned = await Cast.Sami.Tasks.AssignTaskAsync(new AssignTaskForm { TaskId = SketchId, PersonId = Cast.Dina.Id }, Ct);
        DateChangeResult moved = await DueAsync(MONDAY);
        Assert.Equal(["Anyone", "Any due"], await Rules.TakeWaitingAsync());

        await Cast.Sami.Undo.UndoAsync(moved.UndoToken!.Value, Ct);
        await Cast.Sami.Undo.UndoAsync(assigned.UndoToken!.Value, Ct);

        Assert.Empty(await Rules.TakeWaitingAsync());
    }

    [Fact]
    public async Task A_new_task_given_to_its_maker_starts_the_rules_for_an_assignment()
    {
        await MakeAsync("Anyone", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson });

        await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Mine");

        Assert.Equal(["Anyone"], await Rules.TakeWaitingAsync());
    }

    [Theory]
    [MemberData(nameof(IncompleteTriggers))]
    public async Task A_trigger_that_misses_or_mixes_what_it_names_is_refused(RuleTriggerForm trigger) =>
        await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => MakeAsync("Broken", trigger));

    [Fact]
    public async Task A_trigger_names_only_what_the_project_offers()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long elsewhere = await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Codename" }, Ct);
        (long size, _, _) = await AddSizeAsync();
        const long nobody = long.MaxValue;

        await RefusedAsync(Refusal.UnknownPerson, new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Chosen, PersonId = nobody });
        await RefusedAsync(Refusal.UnknownTeam, new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake, Choice = RuleTriggerChoice.Chosen, TeamId = nobody });
        await RefusedAsync(Refusal.UnknownTag, new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = nobody });
        await RefusedAsync(Refusal.UnknownField, FieldIs(elsewhere, RuleTriggerChoice.Any));
        await RefusedAsync(Refusal.UnknownOption, new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, Choice = RuleTriggerChoice.Chosen, FieldId = size, OptionId = nobody });
        await RefusedAsync(Refusal.UnknownSection, RuleCast.MovedTo(nobody));

        Task RefusedAsync(Refusal refusal, RuleTriggerForm trigger) => TestWorkspace.AssertRefusedAsync(refusal, () => MakeAsync("Broken", trigger));
    }

    [Fact]
    public async Task What_changers_may_name_is_offered_to_them_and_a_reader_sees_only_what_the_rules_name()
    {
        long urgent = await TagAsync("Urgent");
        await TagAsync("Calm");
        (long size, _, _) = await AddSizeAsync();
        await MakeAsync("Urgent added", new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = urgent });
        await MakeAsync("Mona", new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Chosen, PersonId = Cast.Mona.Id });

        RuleChoices offered = (await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Choices;
        RuleChoices read = (await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct)).Choices;

        Assert.Equal(["Calm", "Urgent"], offered.Tags.Select(tag => tag.Name));
        Assert.Contains("Omar Haddad", offered.People.Select(person => person.Name));
        Assert.Equal(["Art", "Studio"], offered.Teams.Select(team => team.Name));
        Assert.Equal((size, 2), (Assert.Single(offered.Fields).Id, offered.Fields[0].Options.Count));
        Assert.Equal(("Urgent", "Mona Al-Saud"), (Assert.Single(read.Tags).Name, Assert.Single(read.People).Name));
        Assert.Equal((0, 0), (read.Teams.Count, read.Fields.Count));
    }

    [Fact]
    public async Task A_tag_only_a_private_project_lists_is_kept_from_whoever_cannot_read_it_and_stays_in_the_rule_they_rename()
    {
        long secret = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        long inSecret = await Cast.Lina.QuickAddAsync(secret, "Plan");
        await Cast.Lina.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = inSecret, OpenedFromProjectId = secret, Name = "Codename" }, Ct);
        long codename = Assert.Single(await Cast.Lina.Tags.GetProjectTagsAsync(secret, Ct)).Id;
        RuleForm form = new()
        {
            ProjectId = Cast.ProjectId,
            Name = "Watch it",
            Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.TagAdded, Choice = RuleTriggerChoice.Chosen, TagId = codename },
            Actions = [RuleCast.Set(WorkStatus.InProgress)],
        };
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => Rules.MakeAsync(Cast.Mona, form));
        form.RuleId = await Rules.MakeAsync(Cast.Lina, form);

        Assert.Equal("Codename", Assert.Single((await Rules.Of(Cast.Lina).GetRulesAsync(Cast.ProjectId, Ct)).Choices.Tags).Name);
        ProjectRules read = await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct);
        Assert.Empty(read.Choices.Tags);
        Assert.Equal(codename, Assert.Single(read.Rules).Trigger.TagId);

        form.Name = "Watch for it";
        await Rules.MakeAsync(Cast.Mona, form);
        Assert.Equal("Watch for it", Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct)).Rules).Name);
    }

    public static TheoryData<RuleTriggerForm> IncompleteTriggers() =>
    [
        new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Chosen },
        new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, PersonId = 1 },
        new RuleTriggerForm { Kind = RuleTriggerKind.AssignedToPerson, Choice = RuleTriggerChoice.Cleared },
        new RuleTriggerForm { Kind = RuleTriggerKind.LandedInIntake, Choice = RuleTriggerChoice.Chosen },
        new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged },
        new RuleTriggerForm { Kind = RuleTriggerKind.FieldChanged, Choice = RuleTriggerChoice.Chosen, FieldId = 1 },
        new RuleTriggerForm { Kind = RuleTriggerKind.TagRemoved, Choice = RuleTriggerChoice.Chosen },
        new RuleTriggerForm { Kind = RuleTriggerKind.DateChanged },
        new RuleTriggerForm { Kind = RuleTriggerKind.DateChanged, Date = (RuleDate)9 },
        new RuleTriggerForm { Kind = RuleTriggerKind.DateComing, Date = RuleDate.Due },
        RuleCast.Comes(RuleDate.Due, new RuleDay(0, RuleDayUnit.WorkingDays)),
        RuleCast.Comes(RuleDate.Due, new RuleDay(RuleDay.MAX_COUNT + 1, RuleDayUnit.Days)),
        RuleCast.Comes(RuleDate.Due, new RuleDay(int.MinValue, RuleDayUnit.Days)),
    ];

    private static RuleTriggerForm FieldIs(long fieldId, RuleTriggerChoice choice) => new() { Kind = RuleTriggerKind.FieldChanged, Choice = choice, FieldId = fieldId };

    private static RuleTriggerForm DateIs(RuleDate date, RuleTriggerChoice choice) => new() { Kind = RuleTriggerKind.DateChanged, Choice = choice, Date = date };

    private protected override Task<long> AddSketchAsync() => Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");

    private Task<DateChangeResult> DueAsync(DateOnly? date) => Cast.Sami.Dates.ChangeDatesAsync(ChangeDatesForm.ForDueDate(SketchId, date), Ct);

    /// <summary>Puts a new Tag on the task and answers its id.</summary>
    private async Task<long> TagAsync(string name)
    {
        await Cast.Mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = SketchId, OpenedFromProjectId = Cast.ProjectId, Name = name }, Ct);
        return (await Cast.Mona.Tags.GetProjectTagsAsync(Cast.ProjectId, Ct)).Single(tag => tag.Name == name).Id;
    }

    /// <summary>Adds the Dropdown Size, with the options Small and Large, to the project.</summary>
    private async Task<(long Size, long Small, long Large)> AddSizeAsync()
    {
        long size = await Cast.Mona.Fields.CreateCustomFieldAsync(
            new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Small", "Large"] }, Ct);
        IReadOnlyList<CustomFieldOptionSummary> options = (await Cast.Mona.Fields.GetProjectFieldsAsync(Cast.ProjectId, Ct)).Single(field => field.Id == size).Options;
        return (size, options[0].Id, options[1].Id);
    }
}
