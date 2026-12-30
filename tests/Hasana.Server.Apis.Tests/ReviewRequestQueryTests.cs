using Hasana.Application.Reviews;
using Hasana.Application.Teams;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Server.Apis.Tests;

/// <summary>What opening the request form asks of the database.</summary>
public sealed class ReviewRequestQueryTests(PostgresContainer postgres) : QueryCountTestsBase(postgres)
{
    private const int MORE_PEOPLE = 60;

    [Fact]
    public async Task Telling_apart_those_who_cannot_open_the_task_takes_no_more_queries_for_more_people()
    {
        long art = await Workspace.CreateTeamAsync("Art");
        long engineering = await Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member lina = await Workspace.AddPersonToAsync("Lina Haddad", (art, TeamRole.Lead));
        await Workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = engineering, PersonId = lina.Id, Role = TeamRole.Member }, Ct);
        TestWorkspace.Member omar = await Workspace.AddPersonToAsync("Omar Salem", (engineering, TeamRole.Member));
        long project = await lina.CreateProjectAsync("Launch", (art, ItemVisibility.Private));
        long task = await lina.QuickAddAsync(project, "Sketch the hero");
        ReviewRequestOptions options = ReviewRequestOptions.None;

        int ofOne = await Queries.OfAsync(async () => options = await lina.Reviews.GetRequestOptionsAsync(task, Ct));
        Assert.Equal([omar.Id], options.OutsiderIds);
        await using (HasanaDbContext db = Workspace.Server.OpenDatabase())
        {
            db.TeamMemberships.AddRange(Enumerable.Range(0, MORE_PEOPLE).Select(index => new TeamMembership
            {
                TeamId = engineering,
                Person = new Person { Name = $"Engineer {index}", Email = $"engineer{index}@example.com", CreatedAt = HasanaServer.START },
                Role = TeamRole.Member,
            }));
            await db.SaveChangesAsync(Ct);
        }

        int ofMany = await Queries.OfAsync(async () => options = await lina.Reviews.GetRequestOptionsAsync(task, Ct));

        Assert.Equal(MORE_PEOPLE + 1, options.OutsiderIds.Count);
        Assert.Equal(ofOne, ofMany);
    }
}
