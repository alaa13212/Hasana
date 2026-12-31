using Hasana.Application.ProjectTemplates;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Teams;
using Hasana.Domain.Reviews;
using Hasana.Domain.Rules;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the Rules of a project template expect, and what becomes of it in the project made from it.</summary>
public sealed class ProjectTemplateRuleExpectedTests(PostgresContainer postgres) : ProjectTemplatePartsTestsBase(postgres)
{
    [Fact]
    public async Task Whoever_fills_a_role_approves_in_the_project_made_and_a_skipped_role_leaves_somebody_to_be_named()
    {
        long link = await Cast.Workspace.KindIdAsync(Cast.ArtId, DeliverableCarries.Link);
        await AddRuleAsync(("Ask", RuleCast.Added), RuleCast.Expect(
            new RuleExpectedForm { KindId = link, Name = "Hero", Approver = ExpectedApprover.Role(DesignerId) },
            new RuleExpectedForm { Name = "Copy", Approver = ExpectedApprover.Role(CrewId) },
            new RuleExpectedForm { Name = "Sizes", Approver = ExpectedApprover.ASKER }));

        Assert.Equal([ExpectedApprover.Person(Cast.Dina.Id), ExpectedApprover.SOMEBODY, ExpectedApprover.ASKER], await ApproversAsync(With(DesignerId, Cast.Dina)));
        Assert.Equal([ExpectedApprover.SOMEBODY, ExpectedApprover.Team(AirId), ExpectedApprover.ASKER], await ApproversAsync(new TemplateRoleFill(CrewId, TeamId: AirId)));

        async Task<IEnumerable<ExpectedApprover?>> ApproversAsync(TemplateRoleFill fill)
        {
            ProjectFromTemplate made = await UseAsync(fill);
            RuleView rule = Assert.Single((await Rules.Of(Cast.Mona).GetRulesAsync(made.ProjectId, Ct)).Rules);
            Assert.Equal((RuleHealth.Works, link), (rule.Health, rule.Actions[0].Expected!.Items[0].KindId));
            return rule.Actions[0].Expected!.Items.Select(item => item.Approver);
        }
    }

    [Fact]
    public async Task A_template_offers_its_roles_and_refuses_what_it_does_not_offer()
    {
        RuleChoices choices = await Parts(Cast.Mona).GetRuleChoicesAsync(Template.Id, null, Ct);

        Assert.Equal(["Designer", "Crew"], choices.Expected.Roles.Select(role => role.Name));
        Assert.True(choices.Expected.CanNameAsker);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTemplateRole, () => AddRuleAsync(("Ask", RuleCast.Added), RuleCast.Expect(new RuleExpectedForm { Name = "Hero", Approver = ExpectedApprover.Role(CrewId + 100) })));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => AddRuleAsync(("Ask", RuleCast.Added), RuleCast.Expect(new RuleExpectedForm { KindId = long.MaxValue })));
    }

    [Fact]
    public async Task A_rule_of_a_template_counts_among_what_uses_the_team_that_approves()
    {
        await AddRuleAsync(("Ask", RuleCast.Added), RuleCast.Expect(new RuleExpectedForm { Name = "Hero", Approver = ExpectedApprover.Team(AirId) }));

        TeamRemovalCheck check = await Cast.Workspace.Server.Api<ITeamRemovalService>(Cast.Workspace.Admin.Browser).CheckAsync(AirId, TeamRemoval.Retire, Ct);

        Assert.Single(check.Uses.TemplateRules);
    }
}
