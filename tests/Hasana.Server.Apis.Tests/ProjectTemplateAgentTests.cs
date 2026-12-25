using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.Teams;
using Hasana.Server.Apis.Tests.Extensions;
using ModelContextProtocol.Client;
using static Hasana.Server.Apis.Tests.AgentClientCalls;

namespace Hasana.Server.Apis.Tests;

/// <summary>What an agent may do with the parts of project templates.</summary>
public sealed class ProjectTemplateAgentTests(PostgresContainer postgres)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_agent_changes_no_part_even_for_a_lead()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartWithAgentToolsAsync(postgres);
        long team = await workspace.CreateTeamAsync("Print");
        TestWorkspace.Member lead = await workspace.AddPersonToAsync("Huda Karim", (team, TeamRole.Lead));
        long template = await workspace.Server.Api<IProjectTemplateService>(lead.Browser).CreateTemplateAsync(new NewProjectTemplateForm { Name = "Posters", TeamId = team }, Ct);
        IProjectTemplatePartService parts = workspace.Server.Api<IProjectTemplatePartService>(lead.Browser);
        long form = await parts.CreateFormAsync(new NewTemplateFormForm { TemplateId = template, Name = "Poster" }, Ct);
        SavedRule rule = await parts.SaveRuleAsync(new TemplateRuleForm { TemplateId = template, Rule = new RuleForm { Name = "Greet", Trigger = RuleCast.Added, Actions = [RuleCast.Say("Hello")] } }, Ct);
        Connected connected = await workspace.Server.Agents.ConnectAsync(lead.Browser);
        await using McpClient agent = await workspace.Server.Agents.OpenMcpAsync(connected.AccessToken);

        (string Tool, Dictionary<string, object?> Arguments)[] calls =
        [
            ("test_make_template_form", new() { ["templateId"] = template, ["name"] = "Banner" }),
            ("test_save_template_rule", new() { ["templateId"] = template }),
            ("test_switch_template_part", new() { ["partId"] = rule.Id }),
            ("test_move_template_part", new() { ["partId"] = form }),
            ("test_delete_template_part", new() { ["partId"] = form }),
        ];
        foreach ((string tool, Dictionary<string, object?> arguments) in calls)
            await agent.AssertRefusedAsync(Refusal.ProjectTemplateChangeNotAllowed, (tool, arguments));

        ProjectTemplateParts seen = await parts.GetPartsAsync(template, Ct);
        Assert.Equal(["Poster"], seen.Forms.Select(item => item.Name));
        Assert.Equal([("Greet", true)], seen.Rules.Rules.Select(item => (item.Name, item.IsOn)));
    }
}
