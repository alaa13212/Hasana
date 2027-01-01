using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The conditions of Rules, the subtasks they run on and the Rules they set off.</summary>
public sealed class RuleConditionTests(PostgresContainer postgres) : RuleFinishedTestsBase(postgres)
{
    private IExpectedDeliverableService Expected => Cast.Workspace.Server.Api<IExpectedDeliverableService>(Cast.Mona.Browser);

    [Fact]
    public async Task A_rule_runs_only_on_tasks_that_pass_its_conditions_groups_included_and_a_miss_is_no_run()
    {
        FilterGroup conditions = new()
        {
            Conditions = [Named("Poster")],
            Groups = [new FilterGroup { IsAny = true, Conditions = [Named("Blue"), new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, HasNone = true }] }],
        };
        long rule = await MakeAsync(("File it", RuleCast.Added), form => form.Conditions = conditions);

        long blue = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Blue poster");
        long red = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Red poster");
        long sky = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Blue sky");

        Assert.Equal((WorkStatus.ToDo, "Finished"), await Rules.OutcomeAsync(blue));
        Assert.Equal((WorkStatus.ToDo, null), await Rules.OutcomeAsync(red));
        Assert.Equal((WorkStatus.ToDo, null), await Rules.OutcomeAsync(sky));
        Assert.Equal([blue], (await RunsAsync(rule)).Select(run => run.Task.Id));
        Assert.Equal(FilterAddress.Write(conditions), FilterAddress.Write((await RuleAsync(rule)).Conditions));
    }

    [Fact]
    public async Task A_rule_keeps_and_asks_for_nobody_beside_a_person_no_answer_beside_an_option_and_a_span_of_days()
    {
        await Cast.Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = Cast.ProjectId, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["None", "Large"] }, Ct);
        FilterGroup conditions = new()
        {
            Conditions =
            [
                new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [$"{Cast.Mona.Id}"], HasNone = true },
                new FilterCondition { Field = FilterField.CustomField, CustomName = "Size", CustomKind = CustomFieldKind.Dropdown, Operator = FilterOperator.Is, Values = ["Large"], HasNone = true },
                new FilterCondition { Field = FilterField.CreatedOn, Operator = FilterOperator.Is, Date = new FilterDate { Kind = RelativeDay.LastDays, Count = 1 } },
                new FilterCondition { Field = FilterField.CreatedOn, Operator = FilterOperator.Is, Date = new FilterDate { Kind = RelativeDay.Between, From = new DateOnly(2020, 1, 1) } },
            ],
        };
        long rule = await MakeAsync(("File it", RuleCast.Added), form => form.Conditions = conditions);

        long unassigned = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");

        Assert.Equal("Finished", (await Rules.OutcomeAsync(unassigned)).Item2);
        List<FilterCondition> kept = (await RuleAsync(rule)).Conditions!.Conditions;
        Assert.All(conditions.Conditions.Zip(kept), pair => Assert.True(pair.First.AsksSameAs(pair.Second)));
        Assert.DoesNotContain(kept, condition => condition.IsUnavailable);
    }

    [Fact]
    public async Task Conditions_are_checked_when_the_rule_s_turn_comes_and_not_again_between_its_actions()
    {
        await Rules.MakeAsync(("Begin", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long second = await MakeAsync(("Close what began", RuleCast.Added), form => (form.Conditions, form.Actions) = (With(WorkStatus.InProgress), [RuleCast.Set(WorkStatus.Done), RuleCast.MoveTo(FinishedId)]));
        long third = await MakeAsync(("Still in progress", RuleCast.Added), form => form.Conditions = With(WorkStatus.InProgress));

        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");

        Assert.Equal((WorkStatus.Done, "Finished"), await Rules.OutcomeAsync(task));
        Assert.Equal([false, false], Assert.Single(await RunsAsync(second)).Actions.Select(action => action.IsSkipped));
        Assert.Empty(await RunsAsync(third));
    }

    [Fact]
    public async Task A_rule_runs_on_a_completed_task_only_when_something_expected_is_missing()
    {
        FilterGroup missing = Of(new FilterCondition { Field = FilterField.ExpectedDeliverables, Operator = FilterOperator.Is, Values = [nameof(ExpectedOutcome.SomeMissing)] });
        await MakeAsync(("Fell short", RuleCast.Completed), form => form.Conditions = missing);
        long lacking = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Lacking");
        long whole = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Whole");
        foreach (long task in new[] { lacking, whole })
            await Expected.SaveAsync(new ExpectedDeliverableForm { TaskId = task, Name = "Hero" }, Ct);

        await Expected.HandOverAsync(new HandOverForm(new ExpectedDeliverableKey(whole, (await Cast.Mona.Tasks.GetTaskAsync(whole, Ct)).Expected.Items[0].Id)), Ct);
        await SetAsync(lacking, WorkStatus.Done);
        await SetAsync(whole, WorkStatus.Done);

        Assert.Equal((WorkStatus.Done, "Finished"), await Rules.OutcomeAsync(lacking));
        Assert.Equal((WorkStatus.Done, null), await Rules.OutcomeAsync(whole));
    }

    [Fact]
    public async Task Conditions_that_ask_for_the_reader_miss_a_value_or_name_what_the_writer_may_not_read_are_refused()
    {
        long hidden = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        (FilterGroup Conditions, Refusal Refusal)[] refused =
        [
            (Of(Assigned(FilterValues.ME)), Refusal.InvalidFilter),
            (new FilterGroup { Groups = [Of(new FilterCondition { Field = FilterField.AssigneeTeam, Operator = FilterOperator.Is, Values = [FilterValues.ME] })] }, Refusal.InvalidFilter),
            (Of(new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{hidden}"] }), Refusal.InvalidFilter),
            (Of(new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [$"{TestWorkspace.UNKNOWN_ID}"] }), Refusal.InvalidFilter),
            (new FilterGroup { Of = FilterOf.Projects, Conditions = [new FilterCondition { Field = FilterField.ProjectLate, Operator = FilterOperator.Is }] }, Refusal.InvalidFilter),
            (Of(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is }), Refusal.IncompleteRule),
            (Of(new FilterCondition { Field = FilterField.DueDate, Operator = FilterOperator.Is, Date = new FilterDate { Kind = RelativeDay.On } }), Refusal.IncompleteRule),
            (Of(Named(" - ")), Refusal.IncompleteRule),
            (new FilterGroup { Conditions = [Named("Poster")], Groups = [new FilterGroup()] }, Refusal.IncompleteRule),
        ];

        foreach ((FilterGroup conditions, Refusal refusal) in refused)
            await TestWorkspace.AssertRefusedAsync(refusal, () => MakeAsync(("Narrow", RuleCast.Added), form => form.Conditions = conditions));

        Assert.Empty((await ReadAsync()).Rules);
    }

    [Fact]
    public async Task What_the_conditions_name_is_told_only_to_whoever_may_read_it()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await MakeAsync(("File it", RuleCast.Added), form => form.Conditions = Of(new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.IsNot, Values = [$"{secret}"] }));

        ProjectRules readByOmar = await Rules.Of(Cast.Omar).GetRulesAsync(Cast.ProjectId, Ct);

        Assert.Equal("Secret launch", (await ReadAsync()).ConditionNames.NameOf(FilterValueType.Project, secret));
        Assert.Null(readByOmar.ConditionNames.NameOf(FilterValueType.Project, secret));
    }

    [Fact]
    public async Task A_rule_whose_condition_names_a_section_that_was_removed_runs_on_nothing()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await MakeAsync(("Not from Doing", RuleCast.Completed), form => form.Conditions = Of(new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.IsNot, Values = [$"{doing}"] }));
        await Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = doing }, Ct);

        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await SetAsync(task, WorkStatus.Done);

        Assert.Equal((WorkStatus.Done, null), await Rules.OutcomeAsync(task));
        RuleView read = await RuleAsync(rule);
        Assert.True(Assert.Single(read.Conditions!.Conditions).IsUnavailable);
        await Rules.Of(Cast.Mona).SaveRuleAsync(Renamed(read), Ct);
    }

    [Fact]
    public async Task The_count_is_of_the_open_tasks_that_match_and_the_asker_may_read()
    {
        long parent = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await AddSubtaskAsync(parent, "Poster proof");
        await SetAsync(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Old poster"), WorkStatus.Done);
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Leaflet");

        Assert.Equal(1, await CountAsync(Of(Named("Poster")), false));
        Assert.Equal(2, await CountAsync(Of(Named("Poster")), true));
        Assert.Equal(2, await CountAsync(null, false));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => Rules.Of(Cast.Omar).CountMatchesAsync(new RuleMatchForm { Holder = RuleHolder.OfProject(Cast.ProjectId) }, Ct));
    }

    [Fact]
    public async Task There_is_no_count_when_a_condition_names_what_the_asker_may_not_read_or_what_does_not_exist()
    {
        long hidden = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");

        long open = await Cast.Mona.CreateProjectAsync("Open launch", Cast.ArtId);

        foreach (FilterOperator compared in new[] { FilterOperator.Is, FilterOperator.IsNot })
        {
            foreach (long project in new[] { hidden, TestWorkspace.UNKNOWN_ID })
            {
                FilterCondition condition = new() { Field = FilterField.Project, Operator = compared, Values = [$"{project}"] };
                Assert.Null(await CountAsync(Of(condition), false));
                Assert.Null(await CountAsync(new FilterGroup { IsAny = true, Conditions = [Named("Poster")], Groups = [Of(condition)] }, false));
            }
        }

        Assert.Equal(1, await CountAsync(Of(new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.IsNot, Values = [$"{open}"] }), false));
    }

    [Fact]
    public async Task A_rule_still_runs_when_its_condition_names_a_project_the_rule_itself_may_not_read()
    {
        long hidden = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        await Cast.Lina.Projects.AddMemberAsync(new ProjectMemberForm { ProjectId = hidden, PersonId = Cast.Mona.Id }, Ct);
        await MakeAsync(("File it", RuleCast.Added), form => form.Conditions = Of(new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.IsNot, Values = [$"{hidden}"] }));

        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");

        Assert.Equal((WorkStatus.ToDo, "Finished"), await Rules.OutcomeAsync(task));
    }

    [Fact]
    public async Task Subtasks_start_a_rule_only_when_it_runs_on_them_or_the_project_lists_them_itself()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long plain = await Rules.MakeAsync(("Plain", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long deep = await MakeAsync(("Deep", RuleCast.Added), form => (form.CanRunOnSubtasks, form.Actions) = (true, [RuleCast.Set(WorkStatus.Done), RuleCast.MoveTo(doing)]));
        long parent = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long part = await AddSubtaskAsync(parent, "Part");
        long inner = await AddSubtaskAsync(part, "Inner part");
        await Rules.RunAsync();

        Assert.Equal((WorkStatus.Done, WorkStatus.Done), (await StatusAsync(part), await StatusAsync(inner)));
        IReadOnlyList<RuleRunView> runs = await RunsAsync(deep);
        Assert.Equal([inner, part, parent], runs.Select(run => run.Task.Id));
        Assert.Equal([null, Refusal.TaskNotInProject], runs[0].Actions.Select(action => action.SkippedFor));

        long listed = await AddSubtaskAsync(await Cast.Mona.QuickAddAsync(await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId), "Elsewhere"), "Listed itself");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = Cast.ProjectId }, Ct);
        await Rules.RunAsync();
        Assert.Equal([listed], (await RunsAsync(plain)).Select(run => run.Task.Id).Except([parent]));
        Assert.Equal((WorkStatus.Done, "Doing"), await Rules.OutcomeAsync(listed));
    }

    [Fact]
    public async Task A_task_added_from_another_project_brings_its_subtasks_to_the_rules_that_run_on_them()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long other = await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId);
        long parent = await Cast.Mona.QuickAddAsync(other, "Poster");
        long part = await AddSubtaskAsync(parent, "Part");
        await Rules.MakeAsync(("Plain", RuleCast.Added), RuleCast.MoveTo(doing));
        long deep = await MakeAsync(("Deep", RuleCast.Added), form => (form.CanRunOnSubtasks, form.Actions) = (true, [RuleCast.Set(WorkStatus.InProgress)]));

        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = Cast.ProjectId }, Ct);

        Assert.Equal((WorkStatus.InProgress, "Doing"), await Rules.OutcomeAsync(parent));
        Assert.Equal(WorkStatus.InProgress, await StatusAsync(part));
        Assert.Equal(new HashSet<long> { parent, part }, (await RunsAsync(deep)).Select(run => run.Task.Id).ToHashSet());
    }

    [Fact]
    public async Task A_subtask_the_project_lists_already_does_not_come_again_with_its_parent()
    {
        long other = await Cast.Mona.CreateProjectAsync("Ideas", Cast.ArtId);
        long parent = await Cast.Mona.QuickAddAsync(other, "Poster");
        long listed = await AddSubtaskAsync(parent, "Listed");
        long inner = await AddSubtaskAsync(listed, "Below the listed one");
        long fresh = await AddSubtaskAsync(parent, "Fresh");
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = Cast.ProjectId }, Ct);
        long deep = await MakeAsync(("Deep", RuleCast.Added), form => (form.CanRunOnSubtasks, form.Actions) = (true, [RuleCast.Set(WorkStatus.InProgress)]));

        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = Cast.ProjectId }, Ct);
        await Rules.RunAsync();

        Assert.Equal(new HashSet<long> { parent, fresh }, (await RunsAsync(deep)).Select(run => run.Task.Id).ToHashSet());
        Assert.Equal((WorkStatus.ToDo, WorkStatus.ToDo), (await StatusAsync(listed), await StatusAsync(inner)));
    }

    [Fact]
    public async Task Another_rule_s_change_starts_only_a_rule_that_lets_it_and_none_comes_back_to_itself()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long quiet = await Rules.MakeAsync(("Quiet", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        long back = await MakeAsync(("Back", RuleCast.Gets(WorkStatus.InProgress)), form => (form.CanBeSetOffByRules, form.Actions) = (true, [RuleCast.MoveTo(doing)]));
        long forth = await MakeAsync(("Forth", RuleCast.MovedTo(doing)), form => (form.CanBeSetOffByRules, form.Actions) = (true, [RuleCast.Set(WorkStatus.ToDo), RuleCast.Set(WorkStatus.InProgress)]));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");

        await SetAsync(task, WorkStatus.InProgress);

        Assert.Equal((WorkStatus.InProgress, "Doing"), await Rules.OutcomeAsync(task));
        Assert.Empty(await RunsAsync(quiet));
        Assert.Equal("Mona Al-Saud", Assert.Single(await RunsAsync(back)).SetOffBy!.Name);
        Assert.Equal("Back", Assert.Single(await RunsAsync(forth)).SetOffBy!.Name);
    }

    [Fact]
    public async Task Rules_that_keep_setting_each_other_off_come_to_an_end()
    {
        WorkStatus[] statuses = [WorkStatus.InProgress, WorkStatus.Done, WorkStatus.ToDo, WorkStatus.InProgress, WorkStatus.Done, WorkStatus.ToDo];
        List<long> rules = new();
        foreach (WorkStatus status in statuses)
            rules.Add(await MakeAsync(($"To {status}", RuleCast.Gets(null)), form => (form.CanBeSetOffByRules, form.Actions) = (true, [RuleCast.Set(status)])));

        await SetAsync(await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch"), WorkStatus.InProgress);
        await Rules.RunAsync();

        foreach (long rule in rules)
        {
            IReadOnlyList<RuleRunView> runs = await RunsAsync(rule);
            Assert.InRange(runs.Count(run => !run.IsStopped), 1, 1 + RuleRun.MAX_SET_OFF_BY_RULES);
            Assert.InRange(runs.Count(run => run.IsStopped), 0, 1);
        }
    }

    private static FilterCondition Named(string words) => new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [words] };

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static FilterGroup Of(FilterCondition condition) => new() { Conditions = [condition] };

    private static FilterGroup With(WorkStatus status) => Of(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [$"{status}"] });

    private RuleForm Renamed(RuleView rule)
    {
        RuleForm form = RuleForm.From(rule, RuleHolder.OfProject(Cast.ProjectId));
        form.Name = "Renamed";
        return form;
    }

    /// <summary>Has Mona make a Rule that moves to Finished, changed by <paramref name="change" /> first.</summary>
    private Task<long> MakeAsync((string Name, RuleTriggerForm Trigger) rule, Action<RuleForm> change)
    {
        RuleForm form = new() { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = rule.Name, Trigger = rule.Trigger, Actions = [RuleCast.MoveTo(FinishedId)] };
        change(form);
        return Rules.MakeAsync(Cast.Mona, form);
    }

    private Task<ProjectRules> ReadAsync() => Rules.Of(Cast.Mona).GetRulesAsync(Cast.ProjectId, Ct);

    private async Task<RuleView> RuleAsync(long ruleId) => (await ReadAsync()).Rules.Single(rule => rule.Id == ruleId);

    private async Task<IReadOnlyList<RuleRunView>> RunsAsync(long ruleId) => (await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Runs;

    private async Task<int?> CountAsync(FilterGroup? conditions, bool canRunOnSubtasks) =>
        (await Rules.Of(Cast.Mona).CountMatchesAsync(new RuleMatchForm { Holder = RuleHolder.OfProject(Cast.ProjectId), Conditions = conditions, CanRunOnSubtasks = canRunOnSubtasks }, Ct)).Count;

    private Task<long> AddSubtaskAsync(long parentId, string name) => Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = name }, Ct);

    private Task<StatusChangeResult> SetAsync(long taskId, WorkStatus status) => Cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private async Task<WorkStatus> StatusAsync(long taskId) => (await Cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Status;
}
