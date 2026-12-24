using Hasana.Domain.Goals;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Tests;

public sealed class ReadScopeTests
{
    private const long PERSON = 7;
    private const long ART = 1;
    private const long ENGINEERING = 2;

    private static readonly ReadScope ART_WORKER = new(PERSON, new ReadReach(false, false, [ART], []));
    private static readonly ReadScope ADMIN = new(PERSON, new ReadReach(true, false, [], []));

    [Fact]
    public void A_scope_carries_the_id_of_its_person() => Assert.Equal(PERSON, ART_WORKER.PersonId);

    [Theory]
    [InlineData(ItemVisibility.Public, ENGINEERING, true)]
    [InlineData(ItemVisibility.Private, ART, true)]
    [InlineData(ItemVisibility.Private, ENGINEERING, false)]
    public void A_project_is_read_when_it_is_public_or_its_team_is_one_the_person_works_on(ItemVisibility visibility, long teamId, bool canRead)
    {
        Project project = new() { Visibility = visibility, TeamId = teamId };

        Assert.Equal(canRead, new[] { project }.AsQueryable().Where(ART_WORKER.Projects).Any());
    }

    [Theory]
    [InlineData(ItemVisibility.Public, ENGINEERING, true)]
    [InlineData(ItemVisibility.Private, ART, true)]
    [InlineData(ItemVisibility.Private, ENGINEERING, false)]
    public void A_task_is_read_when_its_project_is(ItemVisibility visibility, long teamId, bool canRead)
    {
        TaskItem task = new() { Project = new Project { Visibility = visibility, TeamId = teamId } };

        Assert.Equal(canRead, new[] { task }.AsQueryable().Where(ART_WORKER.Tasks).Any());
    }

    [Fact]
    public void A_workspace_admin_reads_every_project_and_task()
    {
        Project project = new() { Visibility = ItemVisibility.Private, TeamId = ENGINEERING };
        TaskItem task = new() { Project = project };

        Assert.True(new[] { project }.AsQueryable().Where(ADMIN.Projects).Any());
        Assert.True(new[] { task }.AsQueryable().Where(ADMIN.Tasks).Any());
    }

    [Theory]
    [InlineData(null, true, true)]
    [InlineData(null, false, false)]
    [InlineData(ENGINEERING, true, false)]
    [InlineData(ART, false, true)]
    public void A_Private_goal_is_read_through_its_team_and_an_Organisation_goal_by_the_lead_of_a_team_with_none_above(long? teamId, bool isTopLead, bool canRead)
    {
        ReadScope scope = new(PERSON, new ReadReach(false, isTopLead, [ART], []));
        Goal goal = new() { Visibility = ItemVisibility.Private, TeamId = teamId };

        Assert.Equal(canRead, new[] { goal }.AsQueryable().Where(scope.Goals).Any());
    }

    [Fact]
    public void A_Private_goal_is_read_by_its_owner_its_members_and_a_workspace_admin()
    {
        Goal owned = new() { Visibility = ItemVisibility.Private, TeamId = ENGINEERING, OwnerId = PERSON };
        Goal joined = new() { Visibility = ItemVisibility.Private, TeamId = ENGINEERING, Members = [new GoalMember { PersonId = PERSON }] };
        Goal other = new() { Visibility = ItemVisibility.Private, TeamId = ENGINEERING, OwnerId = PERSON + 1, Members = [new GoalMember { PersonId = PERSON + 1 }] };
        Goal open = new() { TeamId = ENGINEERING };
        Goal[] goals = [owned, joined, other, open];

        Assert.Equal([owned, joined, open], goals.AsQueryable().Where(ART_WORKER.Goals));
        Assert.Equal(goals, goals.AsQueryable().Where(ADMIN.Goals));
    }

    [Fact]
    public void A_member_of_a_private_project_reads_it_and_its_tasks_but_not_another_one()
    {
        Project joined = new() { Visibility = ItemVisibility.Private, TeamId = ENGINEERING, Members = [new ProjectMember { PersonId = PERSON }] };
        Project other = new() { Visibility = ItemVisibility.Private, TeamId = ENGINEERING, Members = [new ProjectMember { PersonId = PERSON + 1 }] };

        Assert.Equal([joined], new[] { joined, other }.AsQueryable().Where(ART_WORKER.Projects));
        Assert.Equal([joined], new[] { joined, other }.Select(project => new TaskItem { Project = project }).AsQueryable().Where(ART_WORKER.Tasks).Select(task => task.Project));
    }
}
