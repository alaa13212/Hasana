using Bunit;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class NameInPlaceTests : LocalisedContextBase
{
    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_project_is_renamed_where_its_name_shows(string code)
    {
        UseLanguage(code);
        Server.Hold<IProjectService>(service => service.RenameAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Rename("project-name", "Lift-off");

        Assert.Equal("Lift-off", page.Find("h1").TextContent.Trim());
        ProjectNameForm sent = Assert.Single(Server.Sent<IProjectService, ProjectNameForm>(service => service.RenameAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, "Lift-off"), (sent.ProjectId, sent.Name));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_refused_name_goes_back()
    {
        UseLanguage("en");
        Server.Refuse<IProjectService>(service => service.RenameAsync(default!, default), Refusal.ProjectChangeNotAllowed);
        IRenderedComponent<ProjectPage> page = ShowProject();

        page.Rename("project-name", "Lift-off");

        page.WaitForAssertion(() => Assert.Single(page.FindAll("[role=alert]")));
        page.WaitForAssertion(() => Assert.Equal("Launch", page.Find("h1").TextContent.Trim()));
    }

    [Fact]
    public void A_project_goes_to_another_team_the_reader_works_on_projects_of()
    {
        UseLanguage("en");
        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default),
            DefaultServerAnswers.TeamListWithRights(team => team.Id == DefaultServerAnswers.RIGGING ? new TeamRights(TeamRole.Lead, TeamRight.WorkOnProjects) : TeamRights.NONE));
        Server.Hold<IProjectService>(service => service.SetTeamAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowProject();

        Assert.Equal(["الشخصيات", "Rigging"], page.OptionsOf("owned-by"));
        page.Pick("owned-by", 1);
        page.Find("#owned-by-confirm").Click();

        Assert.Equal("Rigging", page.Find("#owned-by").TextContent.Trim());
        ProjectTeamForm sent = Assert.Single(Server.Sent<IProjectService, ProjectTeamForm>(service => service.SetTeamAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.LAUNCH, DefaultServerAnswers.RIGGING), (sent.ProjectId, sent.TeamId));
    }

    [Fact]
    public void A_team_is_renamed_by_whoever_manages_it_and_by_nobody_else()
    {
        UseLanguage("en");
        IRenderedComponent<TeamPage> page = ShowTeam();

        page.Rename("team-name", "Riggers");

        Assert.Equal("Riggers", page.Find("h1").TextContent.Trim());
        TeamNameForm sent = Assert.Single(Server.Sent<ITeamService, TeamNameForm>(service => service.RenameTeamAsync(default!, default)));
        Assert.Equal((DefaultServerAnswers.RIGGING, "Riggers"), (sent.TeamId, sent.Name));

        Server.Answer<ITeamService, TeamList>(service => service.GetTeamsAsync(default), DefaultServerAnswers.TeamListWithRights(_ => TeamRights.NONE));
        Assert.Empty(ShowTeam().FindAll("h1 button"));
    }

    [Fact]
    public void A_portfolio_is_renamed_where_its_name_shows()
    {
        UseLanguage("en");
        Server.Hold<IPortfolioService>(service => service.RenameAsync(default!, default));
        IRenderedComponent<PortfolioPage> page = Render<PortfolioPage>(parameters => parameters.Add(portfolio => portfolio.PortfolioId, DefaultServerAnswers.ROADMAP));

        page.Rename("portfolio-name", "Next year");

        Assert.Equal("Next year", page.Find("h1").TextContent.Trim());
        Assert.Equal("Next year", Assert.Single(Server.Sent<IPortfolioService, PortfolioNameForm>(service => service.RenameAsync(default!, default))).Name);
    }

    private IRenderedComponent<ProjectPage> ShowProject() => Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));

    private IRenderedComponent<TeamPage> ShowTeam() => Render<TeamPage>(parameters => parameters.Add(team => team.TeamId, DefaultServerAnswers.RIGGING));
}
