using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

/// <summary>The conditions of Rules, the subtasks they run on and the Rules they set off.</summary>
public sealed class RuleConditionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private RuleCast _rules = null!;
    private long _finished;

    public async ValueTask InitializeAsync()
    {
        (_cast, _rules) = await RuleCast.StartWithWorkersAsync(postgres);
        _finished = await _rules.AddSectionAsync("Finished");
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_rule_runs_only_on_tasks_that_pass_its_conditions_groups_included_and_a_miss_is_no_run()
    {
        FilterGroup conditions = new()
        {
            Conditions = [Named("Poster")],
            Groups = [new FilterGroup { IsAny = true, Conditions = [Named("Blue"), new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.IsNotEmpty }] }],
        };
        long rule = await MakeAsync(("File it", RuleCast.Added), form => form.Conditions = conditions);

        long blue = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Blue poster");
        long red = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Red poster");
        long sky = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Blue sky");

        Assert.Equal((WorkStatus.ToDo, "Finished"), await _rules.OutcomeAsync(blue));
        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(red));
        Assert.Equal((WorkStatus.ToDo, null), await _rules.OutcomeAsync(sky));
        Assert.Equal([blue], (await RunsAsync(rule)).Select(run => run.Task.Id));
        Assert.Equal(FilterAddress.Write(conditions), FilterAddress.Write((await RuleAsync(rule)).Conditions));
    }

    [Fact]
    public async Task Conditions_are_checked_when_the_rule_s_turn_comes_and_not_again_between_its_actions()
    {
        await _rules.MakeAsync(("Begin", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long second = await MakeAsync(("Close what began", RuleCast.Added), form => (form.Conditions, form.Actions) = (With(WorkStatus.InProgress), [RuleCast.Set(WorkStatus.Done), RuleCast.MoveTo(_finished)]));
        long third = await MakeAsync(("Still in progress", RuleCast.Added), form => form.Conditions = With(WorkStatus.InProgress));

        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");

        Assert.Equal((WorkStatus.Done, "Finished"), await _rules.OutcomeAsync(task));
        Assert.Equal([false, false], Assert.Single(await RunsAsync(second)).Actions.Select(action => action.IsSkipped));
        Assert.Empty(await RunsAsync(third));
    }

    [Fact]
    public async Task Conditions_that_ask_for_the_reader_miss_a_value_or_name_what_the_writer_may_not_read_are_refused()
    {
        long hidden = await _cast.Lina.CreateProjectAsync("Secret launch", (_cast.StudioId, ItemVisibility.Private));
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
        long secret = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        await MakeAsync(("File it", RuleCast.Added), form => form.Conditions = Of(new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.IsNot, Values = [$"{secret}"] }));

        ProjectRules readByOmar = await _rules.Of(_cast.Omar).GetRulesAsync(_cast.ProjectId, Ct);

        Assert.Equal("Secret launch", (await ReadAsync()).ConditionNames.NameOf(FilterValueType.Project, secret));
        Assert.Null(readByOmar.ConditionNames.NameOf(FilterValueType.Project, secret));
    }

    [Fact]
    public async Task A_rule_whose_condition_names_a_section_that_was_removed_runs_on_nothing()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long rule = await MakeAsync(("Not from Doing", RuleCast.Completed), form => form.Conditions = Of(new FilterCondition { Field = FilterField.Section, Operator = FilterOperator.IsNot, Values = [$"{doing}"] }));
        await _cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _cast.ProjectId, SectionId = doing }, Ct);

        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");
        await SetAsync(task, WorkStatus.Done);

        Assert.Equal((WorkStatus.Done, null), await _rules.OutcomeAsync(task));
        RuleView read = await RuleAsync(rule);
        Assert.True(Assert.Single(read.Conditions!.Conditions).IsUnavailable);
        await _rules.Of(_cast.Mona).SaveRuleAsync(Renamed(read), Ct);
    }

    [Fact]
    public async Task The_count_is_of_the_open_tasks_that_match_and_the_asker_may_read()
    {
        long parent = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Poster");
        await AddSubtaskAsync(parent, "Poster proof");
        await SetAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Old poster"), WorkStatus.Done);
        await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Leaflet");

        Assert.Equal(1, await CountAsync(Of(Named("Poster")), false));
        Assert.Equal(2, await CountAsync(Of(Named("Poster")), true));
        Assert.Equal(2, await CountAsync(null, false));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => _rules.Of(_cast.Omar).CountMatchesAsync(new RuleMatchForm { ProjectId = _cast.ProjectId }, Ct));
    }

    [Fact]
    public async Task Subtasks_start_a_rule_only_when_it_runs_on_them_or_the_project_lists_them_itself()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long plain = await _rules.MakeAsync(("Plain", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));
        long deep = await MakeAsync(("Deep", RuleCast.Added), form => (form.CanRunOnSubtasks, form.Actions) = (true, [RuleCast.Set(WorkStatus.Done), RuleCast.MoveTo(doing)]));
        long parent = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Poster");
        long part = await AddSubtaskAsync(parent, "Part");
        long inner = await AddSubtaskAsync(part, "Inner part");
        await _rules.RunAsync();

        Assert.Equal((WorkStatus.Done, WorkStatus.Done), (await StatusAsync(part), await StatusAsync(inner)));
        IReadOnlyList<RuleRunView> runs = await RunsAsync(deep);
        Assert.Equal([inner, part, parent], runs.Select(run => run.Task.Id));
        Assert.Equal([null, Refusal.TaskNotInProject], runs[0].Actions.Select(action => action.SkippedFor));

        long listed = await AddSubtaskAsync(await _cast.Mona.QuickAddAsync(await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId), "Elsewhere"), "Listed itself");
        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = listed, ProjectId = _cast.ProjectId }, Ct);
        await _rules.RunAsync();
        Assert.Equal([listed], (await RunsAsync(plain)).Select(run => run.Task.Id).Except([parent]));
        Assert.Equal((WorkStatus.Done, "Doing"), await _rules.OutcomeAsync(listed));
    }

    [Fact]
    public async Task A_task_added_from_another_project_brings_its_subtasks_to_the_rules_that_run_on_them()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long other = await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId);
        long parent = await _cast.Mona.QuickAddAsync(other, "Poster");
        long part = await AddSubtaskAsync(parent, "Part");
        await _rules.MakeAsync(("Plain", RuleCast.Added), RuleCast.MoveTo(doing));
        long deep = await MakeAsync(("Deep", RuleCast.Added), form => (form.CanRunOnSubtasks, form.Actions) = (true, [RuleCast.Set(WorkStatus.InProgress)]));

        await _cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = parent, ProjectId = _cast.ProjectId }, Ct);

        Assert.Equal((WorkStatus.InProgress, "Doing"), await _rules.OutcomeAsync(parent));
        Assert.Equal(WorkStatus.InProgress, await StatusAsync(part));
        Assert.Equal(new HashSet<long> { parent, part }, (await RunsAsync(deep)).Select(run => run.Task.Id).ToHashSet());
    }

    [Fact]
    public async Task Another_rule_s_change_starts_only_a_rule_that_lets_it_and_none_comes_back_to_itself()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long quiet = await _rules.MakeAsync(("Quiet", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.Done));
        long back = await MakeAsync(("Back", RuleCast.Gets(WorkStatus.InProgress)), form => (form.CanBeSetOffByRules, form.Actions) = (true, [RuleCast.MoveTo(doing)]));
        long forth = await MakeAsync(("Forth", RuleCast.MovedTo(doing)), form => (form.CanBeSetOffByRules, form.Actions) = (true, [RuleCast.Set(WorkStatus.ToDo), RuleCast.Set(WorkStatus.InProgress)]));
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch");

        await SetAsync(task, WorkStatus.InProgress);

        Assert.Equal((WorkStatus.InProgress, "Doing"), await _rules.OutcomeAsync(task));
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

        await SetAsync(await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch"), WorkStatus.InProgress);
        await _rules.RunAsync();

        foreach (long rule in rules)
            Assert.InRange((await RunsAsync(rule)).Count, 1, 1 + RuleRun.MAX_SET_OFF_BY_RULES);
    }

    private static FilterCondition Named(string words) => new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = [words] };

    private static FilterCondition Assigned(string person) => new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [person] };

    private static FilterGroup Of(FilterCondition condition) => new() { Conditions = [condition] };

    private static FilterGroup With(WorkStatus status) => Of(new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [$"{status}"] });

    private RuleForm Renamed(RuleView rule)
    {
        RuleForm form = RuleForm.From(rule, _cast.ProjectId);
        form.Name = "Renamed";
        return form;
    }

    /// <summary>Has Mona make a Rule that moves to Finished, changed by <paramref name="change" /> first.</summary>
    private Task<long> MakeAsync((string Name, RuleTriggerForm Trigger) rule, Action<RuleForm> change)
    {
        RuleForm form = new() { ProjectId = _cast.ProjectId, Name = rule.Name, Trigger = rule.Trigger, Actions = [RuleCast.MoveTo(_finished)] };
        change(form);
        return _rules.MakeAsync(_cast.Mona, form);
    }

    private Task<ProjectRules> ReadAsync() => _rules.Of(_cast.Mona).GetRulesAsync(_cast.ProjectId, Ct);

    private async Task<RuleView> RuleAsync(long ruleId) => (await ReadAsync()).Rules.Single(rule => rule.Id == ruleId);

    private async Task<IReadOnlyList<RuleRunView>> RunsAsync(long ruleId) => (await _rules.Of(_cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = ruleId }, Ct)).Runs;

    private Task<int> CountAsync(FilterGroup? conditions, bool canRunOnSubtasks) =>
        _rules.Of(_cast.Mona).CountMatchesAsync(new RuleMatchForm { ProjectId = _cast.ProjectId, Conditions = conditions, CanRunOnSubtasks = canRunOnSubtasks }, Ct);

    private Task<long> AddSubtaskAsync(long parentId, string name) => _cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parentId, Name = name }, Ct);

    private Task<StatusChangeResult> SetAsync(long taskId, WorkStatus status) => _cast.Mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private async Task<WorkStatus> StatusAsync(long taskId) => (await _cast.Mona.Tasks.GetTaskAsync(taskId, Ct)).Status;
}
