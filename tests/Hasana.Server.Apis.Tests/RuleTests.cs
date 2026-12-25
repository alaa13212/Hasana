using Hasana.Application.Filtering;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>Making, changing, ordering, switching and deleting a project's Rules.</summary>
public sealed class RuleTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;
    private RuleCast _rules = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        _rules = new RuleCast(_cast);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task A_new_rule_is_on_and_comes_last_with_its_actions_in_order()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long done = await _rules.AddSectionAsync("Finished");
        await _rules.MakeAsync(("  Start what arrives ", RuleCast.MovedTo(doing)), RuleCast.Set(WorkStatus.InProgress));
        await _rules.MakeAsync(("File it", RuleCast.Completed), RuleCast.MoveTo(done), RuleCast.Set(WorkStatus.ToDo));

        ProjectRules read = await ReadAsync(_cast.Mona);

        Assert.Equal(("Spring release", true, false), (read.HolderName, read.CanChange, read.IsPaused));
        Assert.Equal([(doing, "Doing"), (done, "Finished")], read.Choices.Sections.Select(section => (section.Id, section.Name)));
        Assert.Equal([("Start what arrives", true), ("File it", true)], read.Rules.Select(rule => (rule.Name, rule.IsOn)));
        Assert.Equal(new RuleTrigger(RuleTriggerKind.MovedToSection, RuleTriggerChoice.Chosen, doing, null), read.Rules[0].Trigger);
        Assert.Equal([new RuleEffect(RuleActionKind.MoveToSection, done, null), new RuleEffect(RuleActionKind.SetStatus, null, WorkStatus.ToDo)], read.Rules[1].Actions);
    }

    [Fact]
    public async Task Whoever_works_on_the_owning_team_s_projects_changes_rules_and_other_readers_only_see_them()
    {
        TestWorkspace.Member guest = await _cast.Workspace.AddPersonToAsync("Gus Guest", (_cast.ArtId, TeamRole.Guest));
        long rule = await _rules.MakeAsync(("Start it", RuleCast.Added), RuleCast.Set(WorkStatus.InProgress));

        foreach (TestWorkspace.Member worker in new[] { _cast.Mona, _cast.Dina, _cast.Sami, _cast.Lina })
        {
            long own = await _rules.MakeAsync(worker, Started(_cast.ProjectId, $"By {worker.Id}"));
            await _rules.Of(worker).SetOnAsync(new RuleSwitchForm { RuleId = own }, Ct);
            await _rules.Of(worker).MoveRuleAsync(new MoveRuleForm { RuleId = own, Places = -1 }, Ct);
            await _rules.Of(worker).DeleteRuleAsync(own, Ct);
            Assert.True((await ReadAsync(worker)).CanChange);
        }

        foreach (TestWorkspace.Member reader in new[] { _cast.Omar, guest })
        {
            await AssertRefusedChangesAsync(reader, rule);
            ProjectRules read = await ReadAsync(reader);
            Assert.False(read.CanChange);
            Assert.Equal(("Start it", true), (Assert.Single(read.Rules).Name, read.Rules[0].IsOn));
        }
    }

    [Fact]
    public async Task A_private_project_s_rules_are_unknown_to_whoever_may_not_read_it()
    {
        long hidden = await _cast.Mona.CreateProjectAsync("Secret launch", (_cast.ArtId, ItemVisibility.Private));
        long rule = await _rules.MakeAsync(_cast.Mona, Started(hidden));

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _rules.Of(_cast.Omar).GetRulesAsync(hidden, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => _rules.MakeAsync(_cast.Omar, Started(hidden)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => _rules.Of(_cast.Omar).DeleteRuleAsync(rule, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => _rules.Of(_cast.Mona).DeleteRuleAsync(TestWorkspace.UNKNOWN_ID, Ct));
    }

    [Fact]
    public async Task An_agent_makes_changes_moves_switches_and_deletes_no_rule()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        long team = await workspace.CreateTeamAsync("Print");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Huda Karim", (team, TeamRole.Lead));
        long project = await lead.CreateProjectAsync("Posters", team);
        IRuleService rules = workspace.Server.Api<IRuleService>(lead.Browser);
        long first = (await rules.SaveRuleAsync(Started(project, "First"), Ct)).Id;
        long second = (await rules.SaveRuleAsync(Started(project, "Second"), Ct)).Id;
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        await agent.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, ("test_save_rule", new Dictionary<string, object?> { ["projectId"] = project, ["ruleId"] = null }));
        await agent.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, ("test_save_rule", new Dictionary<string, object?> { ["projectId"] = project, ["ruleId"] = first }));
        await agent.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, ("test_switch_rule", new Dictionary<string, object?> { ["ruleId"] = first }));
        await agent.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, ("test_move_rule", new Dictionary<string, object?> { ["ruleId"] = second }));
        await agent.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, ("test_duplicate_rule", new Dictionary<string, object?> { ["ruleId"] = first }));
        await agent.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, ("test_delete_rule", new Dictionary<string, object?> { ["ruleId"] = first }));

        Assert.Equal([("First", true), ("Second", true)], (await rules.GetRulesAsync(project, Ct)).Rules.Select(rule => (rule.Name, rule.IsOn)));
    }

    [Fact]
    public async Task A_rule_that_misses_something_is_not_saved()
    {
        long elsewhere = await _rules.AddSectionAsync("Elsewhere", await _cast.Mona.CreateProjectAsync("Ideas", _cast.ArtId));
        RuleActionForm start = RuleCast.Set(WorkStatus.InProgress);
        (RuleTriggerForm Trigger, RuleActionForm[] Actions)[] incomplete =
        [
            (new RuleTriggerForm(), [start]),
            (new RuleTriggerForm { Kind = RuleTriggerKind.MovedToSection, Choice = RuleTriggerChoice.Chosen }, [start]),
            (new RuleTriggerForm { Kind = RuleTriggerKind.MovedToSection, Choice = RuleTriggerChoice.AnyCompleted }, [start]),
            (new RuleTriggerForm { Kind = RuleTriggerKind.StatusSet, Choice = RuleTriggerChoice.Chosen }, [start]),
            (RuleCast.Added, []),
            (RuleCast.Added, [start, new RuleActionForm()]),
            (RuleCast.Added, [new RuleActionForm { Kind = RuleActionKind.MoveToSection }]),
            (RuleCast.Added, [new RuleActionForm { Kind = RuleActionKind.SetStatus }]),
            (RuleCast.Added, [RuleCast.Set(WorkStatus.Approved)]),
            (RuleCast.Added, [RuleCast.Set(WorkStatus.InReview)]),
        ];
        foreach ((RuleTriggerForm trigger, RuleActionForm[] actions) in incomplete)
            await TestWorkspace.AssertRefusedAsync(Refusal.IncompleteRule, () => _rules.MakeAsync(("Unfinished", trigger), actions));

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingRuleName, () => _rules.MakeAsync((" ", RuleCast.Added), start));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => _rules.MakeAsync(("Away", RuleCast.Added), RuleCast.MoveTo(elsewhere)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => _rules.MakeAsync(("Away", RuleCast.MovedTo(elsewhere)), start));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRuleActions, () => _rules.MakeAsync(("Long", RuleCast.Added), Enumerable.Repeat(start, Rule.MAX_ACTIONS + 1).ToArray()));
        Assert.Empty((await ReadAsync(_cast.Mona)).Rules);

        await _rules.MakeAsync(("Longest", RuleCast.Added), Enumerable.Repeat(start, Rule.MAX_ACTIONS).ToArray());
        Assert.Equal(20, Assert.Single((await ReadAsync(_cast.Mona)).Rules).Actions.Count);
    }

    [Fact]
    public async Task A_51st_rule_is_refused_until_one_is_deleted()
    {
        long first = 0;
        for (int made = 0; made < 50; made++)
        {
            long id = await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, $"Rule {made}"));
            first = made == 0 ? id : first;
        }

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRules, () => _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId)));
        await _rules.Of(_cast.Mona).DeleteRuleAsync(first, Ct);
        await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, "Last"));

        IReadOnlyList<RuleView> rules = (await ReadAsync(_cast.Mona)).Rules;
        Assert.Equal((50, "Rule 1", "Last"), (rules.Count, rules[0].Name, rules[^1].Name));
    }

    [Fact]
    public async Task Rules_are_ordered_changed_switched_and_deleted_and_project_activity_records_all_but_the_order()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long first = await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, "First"));
        long second = await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, "Second"));
        long third = await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, "Third"));
        IRuleService rules = _rules.Of(_cast.Mona);

        await rules.MoveRuleAsync(new MoveRuleForm { RuleId = third, Places = -2 }, Ct);
        await rules.MoveRuleAsync(new MoveRuleForm { RuleId = first, Places = 9 }, Ct);
        Assert.Equal([third, second, first], (await ReadAsync(_cast.Mona)).Rules.Select(rule => rule.Id));

        RuleForm changed = new() { Holder = RuleHolder.OfProject(_cast.ProjectId), RuleId = second, Version = 1, Name = "Second, better", Trigger = RuleCast.MovedAnywhere, Actions = [RuleCast.MoveTo(doing)] };
        Assert.Equal(new SavedRule(second, 2), await rules.SaveRuleAsync(changed, Ct));
        Assert.Equal(new SavedRule(second, 2), await rules.SaveRuleAsync(changed, Ct));
        await rules.SetOnAsync(new RuleSwitchForm { RuleId = second }, Ct);
        await rules.SetOnAsync(new RuleSwitchForm { RuleId = second }, Ct);
        await rules.SetOnAsync(new RuleSwitchForm { RuleId = second, IsOn = true }, Ct);
        await rules.DeleteRuleAsync(third, Ct);

        IReadOnlyList<RuleView> read = (await ReadAsync(_cast.Mona)).Rules;
        Assert.Equal([("Second, better", RuleTriggerKind.MovedToSection), ("First", RuleTriggerKind.AddedToProject)], read.Select(rule => (rule.Name, rule.Trigger.Kind)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => rules.SetOnAsync(new RuleSwitchForm { RuleId = third, IsOn = true }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRule, () => rules.SaveRuleAsync(new RuleForm { Holder = RuleHolder.OfProject(_cast.ProjectId), RuleId = third, Name = "Back", Trigger = RuleCast.Added, Actions = [RuleCast.MoveTo(doing)] }, Ct));
        List<ProjectActivityView> activity = (await _cast.Workspace.Server.Api<IProjectOverviewService>(_cast.Omar.Browser).GetActivityAsync(_cast.ProjectId, Ct)).Where(entry => entry.Kind != ProjectActivityKind.Made).ToList();
        Assert.Equal(
            [
                (ProjectActivityKind.RuleDeleted, "Third"),
                (ProjectActivityKind.RuleSwitchedOn, "Second, better"),
                (ProjectActivityKind.RuleSwitchedOff, "Second, better"),
                (ProjectActivityKind.RuleChanged, "Second, better"),
                (ProjectActivityKind.RuleMade, "Third"),
                (ProjectActivityKind.RuleMade, "Second"),
                (ProjectActivityKind.RuleMade, "First"),
            ],
            activity.Select(entry => (entry.Kind, entry.ToLabelOrName!)));
        Assert.All(activity, entry => Assert.Equal(_cast.Mona.Id, entry.Actor.Id));
    }

    [Fact]
    public async Task Two_rules_made_at_once_take_the_last_place_of_a_project_with_room_for_one()
    {
        for (int made = 0; made < 49; made++)
            await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, $"Rule {made}"));

        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, "One"))),
            TestWorkspace.OutcomeAsync(() => _rules.MakeAsync(_cast.Sami, Started(_cast.ProjectId, "Other"))));

        Assert.Equal([null, Refusal.TooManyRules], outcomes.Order());
        Assert.Equal(50, (await ReadAsync(_cast.Mona)).Rules.Count);
    }

    [Fact]
    public async Task A_removed_section_stays_chosen_and_keeps_nobody_from_changing_the_rest_of_the_rule()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        long rule = await _rules.MakeAsync(("Start it", RuleCast.MovedTo(doing)), RuleCast.MoveTo(doing), RuleCast.Set(WorkStatus.InProgress));

        await _cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _cast.ProjectId, SectionId = doing }, Ct);

        RuleView read = Assert.Single((await ReadAsync(_cast.Mona)).Rules);
        Assert.Equal((RuleTriggerChoice.Chosen, doing, doing), (read.Trigger.Choice, read.Trigger.SectionId, read.Actions[0].SectionId));
        RuleForm form = RuleForm.From(read, RuleHolder.OfProject(_cast.ProjectId));
        form.Name = "Renamed";
        await _rules.Of(_cast.Mona).SaveRuleAsync(form, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => _rules.MakeAsync(("New", RuleCast.Added), RuleCast.MoveTo(doing)));
        await _rules.Of(_cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = rule }, Ct);
    }

    [Fact]
    public async Task A_copy_comes_right_below_switched_off_and_counts_toward_the_limit()
    {
        long doing = await _rules.AddSectionAsync("Doing");
        RuleForm form = new()
        {
            Holder = RuleHolder.OfProject(_cast.ProjectId),
            Name = "First",
            Trigger = RuleCast.MovedTo(doing),
            Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Milestone, Operator = FilterOperator.Is }] },
            CanRunOnSubtasks = true,
            CanBeSetOffByRules = true,
            Actions = [RuleCast.Set(WorkStatus.InProgress), RuleCast.MoveTo(doing)],
        };
        long first = await _rules.MakeAsync(_cast.Mona, form);
        for (int made = 1; made < 49; made++)
            await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId, $"Rule {made}"));
        IRuleService rules = _rules.Of(_cast.Sami);

        long copy = await rules.DuplicateRuleAsync(new DuplicateRuleForm { RuleId = first, Name = "First (copy)" }, Ct);

        IReadOnlyList<RuleView> read = (await ReadAsync(_cast.Mona)).Rules;
        Assert.Equal([(first, "First", true), (copy, "First (copy)", false)], read.Take(2).Select(rule => (rule.Id, rule.Name, rule.IsOn)));
        RuleForm copied = RuleForm.From(read[1], RuleHolder.OfProject(_cast.ProjectId));
        copied.Name = "First";
        Assert.True(copied.IsAsSaved(read[0]));
        Assert.Equal((null, "Sami Nasser"), (read[1].Recent, read[1].LastSave!.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRules, () => rules.DuplicateRuleAsync(new DuplicateRuleForm { RuleId = first, Name = "Again" }, Ct));
    }

    [Fact]
    public async Task A_change_of_an_older_version_is_refused_until_it_is_one_of_the_latest()
    {
        long rule = await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId));
        RuleForm mine = RuleForm.From(Assert.Single((await ReadAsync(_cast.Mona)).Rules), RuleHolder.OfProject(_cast.ProjectId));
        RuleForm theirs = RuleForm.From(Assert.Single((await ReadAsync(_cast.Sami)).Rules), RuleHolder.OfProject(_cast.ProjectId));
        (mine.Name, theirs.Name) = ("Mine", "Theirs");
        IRuleService rules = _rules.Of(_cast.Mona);
        await _rules.Of(_cast.Sami).SaveRuleAsync(theirs, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.RuleSavedMeanwhile, () => rules.SaveRuleAsync(mine, Ct));
        RuleView now = Assert.Single((await ReadAsync(_cast.Mona)).Rules);
        Assert.Equal(("Theirs", "Sami Nasser"), (now.Name, now.LastSave!.Name));

        mine.Version = now.Version;
        await _rules.Of(_cast.Sami).SetOnAsync(new RuleSwitchForm { RuleId = rule }, Ct);
        await rules.SaveRuleAsync(mine, Ct);
        now = Assert.Single((await ReadAsync(_cast.Mona)).Rules);
        Assert.Equal(("Mine", false), (now.Name, now.IsOn));
    }

    [Fact]
    public async Task Two_changes_of_one_version_at_once_save_only_one()
    {
        await _rules.MakeAsync(_cast.Mona, Started(_cast.ProjectId));
        RuleView read = Assert.Single((await ReadAsync(_cast.Mona)).Rules);
        RuleForm mine = RuleForm.From(read, RuleHolder.OfProject(_cast.ProjectId));
        RuleForm theirs = RuleForm.From(read, RuleHolder.OfProject(_cast.ProjectId));
        (mine.Name, theirs.Name) = ("Mine", "Theirs");

        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => _rules.MakeAsync(_cast.Mona, mine)), TestWorkspace.OutcomeAsync(() => _rules.MakeAsync(_cast.Sami, theirs)));

        Assert.Equal([null, Refusal.RuleSavedMeanwhile], outcomes.Order());
    }

    private static RuleForm Started(long projectId, string name = "Start it") =>
        new() { Holder = RuleHolder.OfProject(projectId), Name = name, Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] };

    private Task<ProjectRules> ReadAsync(TestWorkspace.Member reader) => _rules.Of(reader).GetRulesAsync(_cast.ProjectId, Ct);

    private async Task AssertRefusedChangesAsync(TestWorkspace.Member member, long ruleId)
    {
        IRuleService rules = _rules.Of(member);
        RuleForm form = Started(_cast.ProjectId, "Mine");
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => rules.SaveRuleAsync(form, Ct));
        form.RuleId = ruleId;
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => rules.SaveRuleAsync(form, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => rules.SetOnAsync(new RuleSwitchForm { RuleId = ruleId }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => rules.MoveRuleAsync(new MoveRuleForm { RuleId = ruleId, Places = 1 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => rules.DeleteRuleAsync(ruleId, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.RuleChangeNotAllowed, () => rules.DuplicateRuleAsync(new DuplicateRuleForm { RuleId = ruleId, Name = "Copy" }, Ct));
    }
}
