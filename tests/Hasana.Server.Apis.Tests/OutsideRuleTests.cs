using Hasana.Application.Agents;
using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.Domain.Agents;
using Hasana.Domain.Rules;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;

namespace Hasana.Server.Apis.Tests;

/// <summary>What Rules do with an Outside request, and the condition that finds them for Rules, people and agents.</summary>
[Collection<OrganisationTests>]
public sealed class OutsideRuleTests(PostgresContainer postgres) : PublicFormTestsBase(postgres)
{
    private RuleCast Rules => new(Cast);

    [Fact]
    public async Task A_rule_that_forwards_it_adds_no_Requester_and_skips_what_is_for_one()
    {
        long rule = await Rules.MakeInIntakeAsync(("To Studio", RuleCast.Lands()), RuleCast.Ask("Which size?"), RuleCast.Say("Hello", RuleRoles.Requester), RuleCast.Follow(RuleRoles.Requester), RuleCast.ForwardTo(Cast.StudioId));

        await SendAsync(await OpenToAnyoneAsync());
        await Rules.RunAsync();

        TaskDetail sent = await OnlyTaskAsync();
        Assert.Equal(("Studio", null, true), (sent.AssigneeTeam?.Name, sent.Requester?.Name, sent.IsOutside));
        Assert.Empty(sent.Followers);
        Assert.Equal([Refusal.NoRequester, Refusal.RuleNobodyToMention, Refusal.RuleNobodyToFollow, null], await Rules.SkippedAsync(rule));
    }

    [Fact]
    public async Task A_projects_rule_that_sends_it_to_an_Intake_adds_no_Requester()
    {
        await Rules.MakeAsync(("Send", RuleCast.Added), RuleCast.SendTo(Cast.StudioId));

        await SendAsync(await OpenToAnyoneAsync());
        await Rules.RunAsync();

        TaskDetail sent = await OnlyTaskAsync();
        Assert.Equal(("Studio", null), (sent.AssigneeTeam?.Name, sent.Requester?.Name));
    }

    [Fact]
    public async Task A_task_a_rule_makes_from_it_has_neither_the_mark_nor_a_Requester()
    {
        long other = await Cast.Mona.CreateProjectAsync("Requests", Cast.ArtId);
        await Rules.MakeAsync(("Copy", RuleCast.Added), RuleCast.CreateIn(other, new RuleNewTaskForm { Name = "Answer them", TeamId = Cast.StudioId }));

        await SendAsync(await OpenToAnyoneAsync());
        await Rules.RunAsync();

        TaskDetail made = await Cast.Dina.Tasks.GetTaskAsync(Assert.Single(await FindAsync(IsOutside(isNo: true))), Ct);
        Assert.Equal(("Answer them", "Studio", null, false), (made.Name, made.AssigneeTeam?.Name, made.Requester?.Name, made.IsOutside));
    }

    [Fact]
    public async Task Outside_requests_are_found_by_people_agents_and_the_conditions_of_a_rule()
    {
        RuleForm form = Rules.InIntake(("Note", RuleCast.Lands()), RuleCast.Say("From outside"));
        form.Conditions = IsOutside();
        long rule = await Rules.MakeAsync(Cast.Dina, form);
        await SendAsync(await OpenToAnyoneAsync());
        long outside = Assert.Single(await TaskIdsAsync());
        long typed = await Cast.Mona.QuickAddAsync(Cast.ProjectId, "Sketch");
        await Cast.Mona.AssignTeamAsync(typed, Cast.ArtId);
        await Rules.RunAsync();

        Assert.Equal([outside], await FindAsync(IsOutside()));
        Assert.Equal([typed], await FindAsync(IsOutside(isNo: true)));
        Assert.Equal(outside, Assert.Single((await Rules.Of(Cast.Mona).GetRunsAsync(new RuleRunsQuery { RuleId = rule }, Ct)).Runs).Task.Id);
        await using McpClient agent = await Cast.Workspace.Server.Agents.OpenMcpAsync((await Cast.Workspace.Server.Agents.ConnectAsync(Cast.Mona.Browser, AgentAccess.ReadOnly)).AccessToken);
        Assert.Contains("is:outside", (await agent.ListToolsAsync(cancellationToken: Ct)).Single(tool => tool.Name == "search").Description);
        foreach (string query in new[] { "is:outside", $"filter={Uri.EscapeDataString(FilterAddress.Write(IsOutside())!)}" })
        {
            Assert.Equal([outside], (await agent.ReadAsync<AgentSearchResults>("search", new { search = new { query } })).Tasks.Items.Select(task => task.Id));
            Assert.Equal([outside], (await agent.ReadAsync<AgentPage<AgentTaskRow>>("list_tasks", new { list = new { query } })).Items.Select(task => task.Id));
        }
    }

    private protected override Task<ArtTeamCast> StartCastAsync() => ArtTeamCast.StartWithWorkersAsync(Postgres);

    private static FilterGroup IsOutside(bool isNo = false) => new() { Conditions = [new FilterCondition { Field = FilterField.Outside, Operator = FilterOperator.Is, IsNo = isNo }] };

    private async Task<TaskDetail> OnlyTaskAsync() => await Cast.Dina.Tasks.GetTaskAsync(Assert.Single(await TaskIdsAsync()), Ct);

    private async Task<IReadOnlyList<long>> FindAsync(FilterGroup where) =>
        (await Cast.Workspace.Server.Api<ISearchService>(Cast.Mona.Browser).SearchAsync(new SearchForm { Where = where }, Ct)).Tasks.Items.Select(task => task.Id).Order().ToList();
}
