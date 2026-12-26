using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Deleting and retiring a team from its page, and bringing a retired one back.</summary>
public sealed class TeamRemovalScreenTests : LocalisedContextBase
{
    private static readonly TeamUses NO_USES = TeamUses.From(new TeamUsesReadout(new RulesInUse([], 0, 0), [], []) { TemplateRuleCount = 0, AssigningCount = 0 });

    public TeamRemovalScreenTests()
    {
        Server.Answer<ITeamRemovalService>(service => service.DeleteAsync(0, default));
        Server.Answer<ITeamRemovalService>(service => service.RetireAsync(0, default));
        Server.Answer<ITeamRemovalService>(service => service.BringBackAsync(0, default));
    }

    [Theory]
    [InlineData("en", "delete-team", "cannot be deleted while it has these:", "Tasks assigned to it, open or closed", "And 2 more")]
    [InlineData("ar", "delete-team", "لا يمكن حذف الفريق", "المهام المسندة إليه، مفتوحة أو مغلقة", "و2 غيرها")]
    [InlineData("en", "retire-team", "cannot be retired while these are open:", "Tasks assigned to it, open or closed", "And 2 more")]
    [InlineData("ar", "retire-team", "لا يمكن إيقاف الفريق", "المهام المسندة إليه، مفتوحة أو مغلقة", "و2 غيرها")]
    public void What_is_in_the_way_is_named_in_place_of_the_button(string code, string action, string told, string kind, string more)
    {
        UseLanguage(code);
        AnswerCheck(new TeamRemovalCheck(
        [
            new TeamHindrance(TeamHindranceKind.Tasks, 3, [new TeamHindranceItem("Draw the fox", "/projects/1/tasks/21")]),
            new TeamHindrance(TeamHindranceKind.DeletedProjects, 1, []),
        ], NO_USES));
        IRenderedComponent<TeamPage> page = Show();

        Open(page, action);

        string note = page.Find($"#{action}-note").TextContent;
        Assert.Contains(told, note);
        Assert.Contains(more, note);
        Assert.Contains(kind, page.Find($"#{action}-note-hindrances-Tasks").TextContent);
        Assert.Equal("/projects/1/tasks/21", page.Find($"#{action}-note-hindrances-Tasks a").GetAttribute("href"));
        Assert.NotNull(page.Find($"#{action}-note-hindrances-DeletedProjects"));
        Assert.Empty(page.FindAll($"#{action}-confirm"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Once this is done, these rules need fixing:", "Task template in Launch", "Form in the project template Film", "2 task templates or forms in projects or project templates you cannot read", "3 rules in project templates you cannot read")]
    [InlineData("ar", "بعد هذا الإجراء ستحتاج هذه القواعد إلى إصلاح:", "قالب مهمة في Launch", "نموذج في قالب المشروع Film", "2 من قوالب المهام أو النماذج في مشاريع أو قوالب مشاريع لا يمكنك رؤيتها", "3 قواعد في قوالب مشاريع لا يمكنك الاطلاع عليها")]
    public void Deleting_names_what_uses_the_team_first_and_then_leaves_its_page(string code, string rules, string template, string form, string hidden, string hiddenRules)
    {
        UseLanguage(code);
        AnswerCheck(new TeamRemovalCheck([], new TeamUses(new RulesInUse([new RuleInUse(5, "Send to art", "Launch", true)], 0, 0), [new TeamRuleInTemplate("Ask art", "Film")],
            [new TeamUse(TeamUseKind.TaskTemplate, "Poster", "Launch"), new TeamUse(TeamUseKind.Form, "Request", "Film") { IsOfProjectTemplate = true }], 2)
        { HiddenTemplateRuleCount = 3 }));
        IRenderedComponent<TeamPage> page = Show();

        Open(page, "delete-team");

        string note = page.Find("#delete-team-note").TextContent;
        Assert.All([rules, "Send to art", "Ask art", "Poster", template, "Request", form, hidden, hiddenRules], words => Assert.Contains(words, note));
        AssertFitsAPhone(page);
        page.Find("#delete-team-confirm").Click();
        Assert.Single(Server.CallsTo<ITeamRemovalService>(service => service.DeleteAsync(0, default)));
        Assert.EndsWith(TeamsPage.ROUTE, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void A_refused_deletion_stays_on_the_page_and_says_why()
    {
        AnswerCheck(new TeamRemovalCheck([], NO_USES));
        Server.Refuse<ITeamRemovalService>(service => service.DeleteAsync(0, default), Refusal.TeamNotEmpty);
        IRenderedComponent<TeamPage> page = Show();
        string address = Services.GetRequiredService<NavigationManager>().Uri;

        Open(page, "delete-team");
        page.Find("#delete-team-confirm").Click();

        Assert.StartsWith("This team still has something in it", page.Find("[role=alert].alert").TextContent.Trim());
        Assert.Equal(address, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Theory]
    [InlineData("en", "Retired")]
    [InlineData("ar", "موقوف")]
    public void A_team_is_retired_and_brought_back_from_its_menu(string code, string retired)
    {
        UseLanguage(code);
        AnswerCheck(new TeamRemovalCheck([], NO_USES));
        IRenderedComponent<TeamPage> page = Show();
        Assert.NotNull(page.Find("#create-sub-team"));

        Open(page, "retire-team");
        AnswerRetired(DefaultServerAnswers.CHARACTERS);
        page.Find("#retire-team-confirm").Click();

        Assert.Single(Server.CallsTo<ITeamRemovalService>(service => service.RetireAsync(0, default)));
        Assert.Equal(retired, page.Find(".badge").TextContent);
        Assert.Empty(page.FindAll("#create-sub-team"));
        AssertFitsAPhone(page);

        page.Find("#team-actions-button").Click();
        Assert.Empty(page.FindAll("#retire-team"));
        page.Find("#bring-back-team").Click();
        Assert.Single(Server.CallsTo<ITeamRemovalService>(service => service.BringBackAsync(0, default)));
    }

    [Fact]
    public void Only_a_workspace_admin_is_offered_to_delete_or_retire_a_team()
    {
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => new TeamRights(TeamRole.Lead, TeamRight.Lead | TeamRight.ManageMembers)));
        IRenderedComponent<TeamPage> page = Show();

        page.Find("#team-actions-button").Click();

        Assert.Empty(page.FindAll("#delete-team, #retire-team, #bring-back-team"));
    }

    [Fact]
    public void A_retired_team_is_not_offered_as_the_parent_of_another()
    {
        AnswerRetired(DefaultServerAnswers.ENGINEERING);
        IRenderedComponent<TeamPage> page = Show();

        page.Find("#team-actions-button").Click();

        Assert.Equal(["Top of the tree", "Art"], page.OptionsOf("place-under"));
    }

    [Theory]
    [InlineData("en", "Retired")]
    [InlineData("ar", "موقوف")]
    public void The_team_tree_marks_a_retired_team(string code, string retired)
    {
        UseLanguage(code);
        AnswerRetired(DefaultServerAnswers.ENGINEERING);

        IRenderedComponent<TeamsPage> page = Render<TeamsPage>();

        Assert.Equal(retired, Assert.Single(page.FindAll(".team-name .badge")).TextContent);
        AssertFitsAPhone(page);
    }

    private static void Open(IRenderedComponent<TeamPage> page, string action)
    {
        page.Find("#team-actions-button").Click();
        page.Find($"#{action}").Click();
    }

    private void AnswerCheck(TeamRemovalCheck check) => Server.Answer<ITeamRemovalService, TeamRemovalCheck>(service => service.CheckAsync(0, default, default), check);

    private void AnswerRetired(long teamId) => Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
        DefaultServerAnswers.TEAM_LIST with { Teams = DefaultServerAnswers.TEAM_LIST.Teams.Select(team => team with { IsRetired = team.Id == teamId }).ToList() });

    private IRenderedComponent<TeamPage> Show() => Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, DefaultServerAnswers.CHARACTERS));
}
