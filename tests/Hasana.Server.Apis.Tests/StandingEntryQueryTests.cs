using Hasana.Application.Projects;
using Hasana.Application.Teams;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

/// <summary>What dropping the standing entries of many people in many projects asks of the database.</summary>
public sealed class StandingEntryQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    [Fact]
    public async Task Many_people_who_stop_reading_many_projects_take_as_manyQueries_as_one_of_one()
    {
        long one = await FillAsync("One", 1);
        long many = await FillAsync("Many", 4);
        await MoveAsync(await FillAsync("First", 1));

        int few = await Queries.OfAsync(() => MoveAsync(one));
        int all = await Queries.OfAsync(() => MoveAsync(many));

        Assert.Equal(few, all);
        await using HasanaDbContext db = Workspace.OpenDatabase();
        Assert.False(await db.ProjectRequiredReviewers.AnyAsync(rule => rule.Project.TeamId == one || rule.Project.TeamId == many, Ct));
    }

    private Task MoveAsync(long teamId) => Workspace.Admin.Teams.MoveTeamAsync(new MoveTeamForm { TeamId = teamId, ParentId = null }, Ct);

    /// <summary>Adds a team with <paramref name="count" /> Private projects, which each require the same <paramref name="count" /> leads of the team above; answers its id.</summary>
    private async Task<long> FillAsync(string name, int count)
    {
        long above = await Workspace.CreateTeamAsync($"{name} above");
        long team = await Workspace.CreateTeamAsync(name, above);
        List<TestWorkspace.Member> leads = new();
        for (int number = 1; number <= count; number++)
            leads.Add(await Workspace.AddPersonToAsync($"{name} lead {number}", (above, TeamRole.Lead)));

        for (int number = 1; number <= count; number++)
        {
            long project = await leads[0].CreateProjectAsync($"{name} {number}", (team, ItemVisibility.Private));
            await leads[0].Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = project, RequiredReviewerIds = leads.Select(lead => lead.Id).ToList() }, Ct);
        }

        return team;
    }
}
