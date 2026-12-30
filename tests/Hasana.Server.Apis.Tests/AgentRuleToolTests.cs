using Hasana.Application.Agents;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Agents;
using Hasana.Domain.People;
using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>The tools an agent reads Rules and their runs with, driven through the MCP endpoint by connections that may only read.</summary>
public sealed class AgentRuleToolTests(PostgresContainer postgres) : RuleTestsBase(postgres)
{
    private const int PAGE = 50;

    [Fact]
    public async Task List_rules_gives_a_projects_Rules_in_order_with_their_steps_named_and_what_needs_fixing()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long gone = await Rules.AddSectionAsync("Review");
        long sort = await Rules.MakeAsync(("Sort", RuleCast.MovedTo(doing)), RuleCast.AssignTo(Cast.Mona), RuleCast.MoveTo(gone));
        long wait = await Rules.MakeAsync(("Wait", RuleCast.MovedTo(gone)), RuleCast.Set(WorkStatus.Done));
        await Cast.Mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = Cast.ProjectId, SectionId = gone }, Ct);
        await Rules.Of(Cast.Mona).SetOnAsync(new RuleSwitchForm { RuleId = wait }, Ct);
        await using McpClient omar = await OpenAsync(Cast.Omar);

        AgentRules read = await ListAsync(omar, new { projectId = Cast.ProjectId });

        Assert.Equal((RuleHolder.OfProject(Cast.ProjectId), "Spring release", false), (read.Holder, read.HolderName, read.IsPaused));
        Assert.Equal([(sort, "Sort", true, RuleHealth.SkipsActions), (wait, "Wait", false, RuleHealth.Stops)], read.Rules.Select(rule => (rule.Id, rule.Name, rule.IsOn, rule.Health)));
        Assert.Equal(new RuleFault(RulePart.Of(RuleStepKind.Action, 2).About(RuleThing.Section, gone), RuleFaultReason.Removed, "Review"), Assert.Single(read.Rules[0].Faults));
        Assert.Equal((RuleTriggerKind.MovedToSection, doing), (read.Rules[0].Trigger.Kind, read.Rules[0].Trigger.SectionId));
        Assert.Equal([(RuleActionKind.Assign, Cast.Mona.Id), (RuleActionKind.MoveToSection, null)], read.Rules[0].Actions.Select(action => (action.Kind, action.PersonId)));
        Assert.Equal([new AgentRuleName(RuleThing.Section, doing, "Doing", false), new AgentRuleName(RuleThing.Section, gone, "Review", false), new AgentRuleName(RuleThing.Person, Cast.Mona.Id, "Mona Al-Saud", false)],
            read.Rules[0].Names.OrderBy(name => name.Thing).ThenBy(name => name.Id));
    }

    [Fact]
    public async Task List_rules_shows_what_a_step_names_and_the_person_may_not_read_as_private()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long backstage = await Rules.AddSectionAsync("Backstage", secret);
        long backroom = await Cast.Mona.CreateProjectAsync("Backroom", (Cast.ArtId, ItemVisibility.Private));
        RuleForm form = new()
        {
            Holder = RuleHolder.OfProject(Cast.ProjectId),
            Name = "File it",
            Trigger = RuleCast.Added,
            Conditions = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{backroom}"] }] },
            Actions = [RuleCast.AddTo(secret, backstage)],
        };
        await Rules.MakeAsync(Cast.Mona, form);
        await using McpClient omar = await OpenAsync(Cast.Omar);
        await using McpClient mona = await OpenAsync(Cast.Mona);

        IReadOnlyList<AgentRuleName> outside = Assert.Single((await ListAsync(omar, new { projectId = Cast.ProjectId })).Rules).Names;
        IReadOnlyList<AgentRuleName> inside = Assert.Single((await ListAsync(mona, new { projectId = Cast.ProjectId })).Rules).Names;

        Assert.Equal([(RuleThing.Section, null, true), (RuleThing.Project, null, true), (RuleThing.Project, null, true)], outside.Select(name => (name.Thing, name.Name, name.IsPrivate)));
        Assert.Equal([(RuleThing.Section, "Backstage", false), (RuleThing.Project, "Secret launch", false), (RuleThing.Project, "Backroom", false)], inside.Select(name => (name.Thing, name.Name, name.IsPrivate)));
    }

    [Fact]
    public async Task List_rules_gives_an_Intakes_Rules_with_private_fields_and_options_marked()
    {
        long secret = await Cast.Lina.CreateProjectAsync("Secret launch", (Cast.StudioId, ItemVisibility.Private));
        long codename = await Cast.Lina.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = secret, Name = "Codename", Kind = CustomFieldKind.Text }, Ct);
        RuleForm form = Rules.InIntake(("Tell", RuleCast.Lands()), RuleCast.AnswerField(codename, "Nadir"), RuleCast.AssignTo(Cast.Mona));
        await Rules.MakeAsync(Cast.Lina, form);
        await using McpClient omar = await OpenAsync(Cast.Omar);
        await using McpClient lina = await OpenAsync(Cast.Lina);

        AgentRules read = await ListAsync(omar, new { teamId = Cast.ArtId });

        Assert.Equal((RuleHolder.OfIntake(Cast.ArtId), "Art"), (read.Holder, read.HolderName));
        Assert.Equal([new AgentRuleName(RuleThing.Person, Cast.Mona.Id, "Mona Al-Saud", false), new AgentRuleName(RuleThing.Field, codename, null, true)], Assert.Single(read.Rules).Names);
        Assert.Null(read.Rules[0].Actions[0].Value);
        AgentRule known = Assert.Single((await ListAsync(lina, new { teamId = Cast.ArtId })).Rules);
        Assert.Equal(("Codename", "Nadir"), (known.Names.Single(name => name.Thing == RuleThing.Field).Name, known.Actions[0].Value?.Text));
    }

    [Fact]
    public async Task List_rules_gives_no_address_of_a_private_item_a_comment_mentions()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long sketch = await Cast.Mona.QuickAddAsync(secret, "Hidden sketch");
        await Rules.MakeAsync(("Tell", RuleCast.Added), RuleCast.Say($"See [x](hasana:task/{sketch}) with [x](hasana:person/{Cast.Dina.Id})"));
        await using McpClient omar = await OpenAsync(Cast.Omar);

        string comment = Assert.Single(Assert.Single((await ListAsync(omar, new { projectId = Cast.ProjectId })).Rules).Actions).Comment!;

        Assert.DoesNotContain($"hasana:task/{sketch}", comment, StringComparison.Ordinal);
        Assert.EndsWith($"with [@Dina Saleh](hasana:person/{Cast.Dina.Id})", comment, StringComparison.Ordinal);
    }

    [Fact]
    public async Task List_rules_takes_exactly_one_of_a_project_and_a_team_that_the_person_may_read()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await using McpClient omar = await OpenAsync(Cast.Omar);

        await omar.AssertRefusedAsync(Refusal.AgentRulesNeedProjectOrTeam, ("list_rules", []));
        await omar.AssertRefusedAsync(Refusal.AgentRulesNeedProjectOrTeam, ("list_rules", McpClientCalls.Args(new { projectId = Cast.ProjectId, teamId = Cast.ArtId })));
        await omar.AssertRefusedAsync(Refusal.UnknownProject, ("list_rules", McpClientCalls.Args(new { projectId = secret })));
        await omar.AssertRefusedAsync(Refusal.UnknownTeam, ("list_rules", McpClientCalls.Args(new { teamId = TestWorkspace.UNKNOWN_ID })));
    }

    [Fact]
    public async Task List_rule_runs_tells_what_each_action_did_and_only_numbers_those_on_a_private_task()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        long rule = await Rules.MakeAsync(("File it", RuleCast.Added), RuleCast.MoveTo(doing), RuleCast.Say($"Ask [x](hasana:person/{Cast.Dina.Id})"), RuleCast.Say("Yours", RuleRoles.Assignee));
        await AddPosterAndHiddenSketchAsync();
        await using McpClient omar = await OpenAsync(Cast.Omar);

        AgentPage<AgentRuleRun> runs = await RunsAsync(omar, new { ruleId = rule });

        Assert.Equal((2, null), (runs.Total, runs.NextCursor));
        AgentRuleRun told = runs.Items.Single(run => run.TaskName == "Poster");
        Assert.Equal((RuleTriggerKind.AddedToProject, "Mona Al-Saud"), (told.Trigger, told.SetOffBy!.Name));
        Assert.Equal([(false, RuleActionKind.MoveToSection, null), (false, RuleActionKind.AddComment, $"Ask [@Dina Saleh](hasana:person/{Cast.Dina.Id})"), (false, RuleActionKind.AddComment, "Yours")], told.Actions.Select(action => (action.IsSkipped, action.Effect!.Value.Kind, action.Effect.Value.Comment)));
        Assert.Equal([null, null, RuleRunNote.NobodyMentioned], told.Actions.Select(action => action.Note));
        Assert.Equal([new AgentRuleName(RuleThing.Section, doing, "Doing", false)], told.Names);
        AgentRuleRun untold = runs.Items.Single(run => run.TaskName != "Poster");
        Assert.Equal((null, "Private task", null, 0), (untold.TaskId, untold.TaskName, untold.SetOffBy, untold.Names.Count));
        Assert.Equal([new RuleRunActionView(1, false, null, null), new RuleRunActionView(2, false, null, null), new RuleRunActionView(3, false, null, null)], untold.Actions);
    }

    [Fact]
    public async Task Both_tools_give_the_Branches_and_the_route_with_what_they_name()
    {
        long doing = await Rules.AddSectionAsync("Doing");
        RuleForm form = new() { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = "Sort", Trigger = RuleCast.Added };
        FilterCondition others = new() { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, Values = [$"{Cast.Mona.Id}"] };
        form.Branches = [BranchCast.When(others, RuleCast.MoveTo(doing)).With(BranchCast.Named("Red")), BranchCast.Otherwise(RuleCast.AssignTo(Cast.Dina))];
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await Rules.RunAsync();
        await using McpClient omar = await OpenAsync(Cast.Omar);

        AgentRule read = Assert.Single((await ListAsync(omar, new { projectId = Cast.ProjectId })).Rules);
        AgentRuleRun run = Assert.Single((await RunsAsync(omar, new { ruleId = rule })).Items);

        Assert.Equal([(1, false, RuleActionKind.MoveToSection), (3, true, RuleActionKind.Assign)], read.Branches.Select(branch => (branch.Position, branch.IsOtherwise, Assert.Single(branch.Actions).Kind)));
        Assert.Equal(2, Assert.Single(read.Branches[0].Branches).Position);
        Assert.Equal(["Dina Saleh", "Doing", "Mona Al-Saud"], read.Names.Select(name => name.Name).Order(StringComparer.Ordinal));
        Assert.Equal((RuleBranchKind.If, true), (Assert.Single(run.Route!.Taken).Kind, run.Route.DidMatchNone));
        Assert.Equal(["Doing", "Mona Al-Saud"], run.Names.Select(name => name.Name).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task An_action_of_a_run_has_the_place_it_has_in_the_Rule_unless_that_would_tell_the_route_of_a_private_task()
    {
        RuleForm form = new() { Holder = RuleHolder.OfProject(Cast.ProjectId), Name = "Sort", Trigger = RuleCast.Added, Actions = [RuleCast.Say("Start")] };
        form.Branches = [BranchCast.Named("Red", RuleCast.Say("Red"), RuleCast.Say("Warm")), BranchCast.Otherwise(RuleCast.Say("Other"))];
        long rule = await Rules.MakeAsync(Cast.Mona, form);
        await AddPosterAndHiddenSketchAsync();
        await using McpClient omar = await OpenAsync(Cast.Omar);

        AgentPage<AgentRuleRun> runs = await RunsAsync(omar, new { ruleId = rule });

        Assert.Equal([(1, "Start"), (4, "Other")], runs.Items.Single(run => run.TaskName == "Poster").Actions.Select(action => (action.Position, action.Effect!.Value.Comment)));
        Assert.Equal([1, 2], runs.Items.Single(run => run.TaskName != "Poster").Actions.Select(action => action.Position));
    }

    [Fact]
    public async Task List_rule_runs_pages_through_the_newest_thousand_and_refuses_a_Rule_the_person_may_not_know()
    {
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        long unknown = await Rules.MakeAsync(Cast.Mona, new RuleForm { Holder = RuleHolder.OfProject(secret), Name = "Start", Trigger = RuleCast.Added, Actions = [RuleCast.Set(WorkStatus.InProgress)] });
        long rule = await Rules.MakeInIntakeAsync(("Start", RuleCast.Lands()), RuleCast.AssignTo(Cast.Mona));
        long task = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        await AddRunsAsync((rule, task), RuleRunsQuery.MAX_RUNS + 1);
        await using McpClient omar = await OpenAsync(Cast.Omar);

        AgentPage<AgentRuleRun> first = await RunsAsync(omar, new { ruleId = rule });
        AgentPage<AgentRuleRun> second = await RunsAsync(omar, new { ruleId = rule, cursor = first.NextCursor });
        AgentPage<AgentRuleRun> last = await RunsAsync(omar, new { ruleId = rule, cursor = $"{RuleRunsQuery.MAX_RUNS - PAGE}" });

        Assert.Equal((PAGE, RuleRunsQuery.MAX_RUNS + 1), (first.Items.Count, first.Total));
        Assert.Equal(PAGE * 2, first.Items.Concat(second.Items).Select(run => run.Id).Distinct().Count());
        Assert.True(first.Items[^1].At > second.Items[0].At);
        Assert.Equal((PAGE, null), (last.Items.Count, last.NextCursor));
        await omar.AssertRefusedAsync(Refusal.InvalidAgentPage, ("list_rule_runs", McpClientCalls.Args(new { ruleId = rule, cursor = $"{RuleRunsQuery.MAX_RUNS}" })));
        await omar.AssertRefusedAsync(Refusal.UnknownRule, ("list_rule_runs", McpClientCalls.Args(new { ruleId = unknown })));
    }

    [Fact]
    public async Task No_tool_reads_the_Rules_of_My_Tasks_not_even_for_the_person_they_are_of()
    {
        long mine = await Rules.MakeAsync(Cast.Mona, new RuleForm
        {
            Holder = RuleHolder.OfPerson(Cast.Mona.Id),
            Name = "Sort",
            Trigger = new RuleTriggerForm { Kind = RuleTriggerKind.NewlyMine },
            Actions = [new RuleActionForm { Kind = RuleActionKind.MoveToRecent }],
        });
        await using McpClient mona = await OpenAsync(Cast.Mona);

        await mona.AssertRefusedAsync(Refusal.UnknownRule, ("list_rule_runs", McpClientCalls.Args(new { ruleId = mine })));
        Assert.Empty((await ListAsync(mona, new { projectId = Cast.ProjectId })).Rules);
        Assert.Empty((await ListAsync(mona, new { teamId = Cast.ArtId })).Rules);
    }

    [Fact]
    public async Task No_tool_makes_changes_orders_switches_or_deletes_a_Rule()
    {
        await using McpClient lina = await OpenAsync(Cast.Lina, AgentAccess.ReadAndChange);

        IEnumerable<McpClientTool> tools = (await lina.ListToolsAsync(cancellationToken: Ct)).Where(tool => tool.Name.Contains("rule", StringComparison.Ordinal));

        Assert.Equal([("list_rule_runs", true), ("list_rules", true)], tools.OrderBy(tool => tool.Name, StringComparer.Ordinal).Select(tool => (tool.Name, tool.ProtocolTool.Annotations!.ReadOnlyHint)));
    }

    private static Task<AgentRules> ListAsync(McpClient agent, object arguments) => agent.ReadAsync<AgentRules>("list_rules", arguments);

    private static Task<AgentPage<AgentRuleRun>> RunsAsync(McpClient agent, object arguments) => agent.ReadAsync<AgentPage<AgentRuleRun>>("list_rule_runs", arguments);

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person, AgentAccess access = AgentAccess.ReadOnly) =>
        await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(person.Browser, access)).AccessToken);

    private protected override Task<ArtTeamCast> StartAsync(PostgresContainer container) => ArtTeamCast.StartWithWorkersAsync(container);

    /// <summary>Has Mona add the tasks Poster and Hidden sketch, and take the latter to a Private project once the Rules ran on both.</summary>
    private async Task AddPosterAndHiddenSketchAsync()
    {
        await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Poster");
        long hidden = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Hidden sketch");
        await Rules.RunAsync();
        long secret = await Cast.Mona.CreateProjectAsync("Secret launch", (Cast.ArtId, ItemVisibility.Private));
        await Cast.Mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = hidden, ProjectId = secret }, Ct);
        await Cast.Mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = hidden, ProjectId = Cast.ProjectId }, Ct);
    }

    /// <summary>Keeps <paramref name="count" /> runs of a Rule on a task, a second apart, the last of them now.</summary>
    private async Task AddRunsAsync((long RuleId, long TaskId) ran, int count)
    {
        DateTimeOffset now = Cast.Workspace.Server.Clock.GetUtcNow();
        await using HasanaDbContext db = Cast.Workspace.OpenDatabase();
        db.RuleRuns.AddRange(Enumerable.Range(0, count).Select(second => new RuleRun { RuleId = ran.RuleId, TaskId = ran.TaskId, At = now.AddSeconds(-second), Trigger = RuleTriggerKind.LandedInIntake, SetOffByKind = ActorKind.Hasana, CauseId = Guid.NewGuid() }));
        await db.SaveChangesAsync(Ct);
    }
}
