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
    public void The_tasks_at_hand_are_those_of_a_readable_project_and_those_the_person_asked_for_or_is_assigned_all_of_them_readable()
    {
        Project hidden = new() { Id = 1, Visibility = ItemVisibility.Private, TeamId = ENGINEERING };
        Project open = new() { Id = 2, Visibility = ItemVisibility.Public, TeamId = ENGINEERING };
        TaskItem inOpen = new() { Project = open, ProjectId = open.Id };
        TaskItem requested = new() { Project = hidden, ProjectId = hidden.Id, RequesterId = PERSON };
        TaskItem assigned = new() { Project = hidden, ProjectId = hidden.Id, AssigneeId = PERSON };
        TaskItem followed = new() { Project = hidden, ProjectId = hidden.Id, Followers = [new TaskFollower { PersonId = PERSON }] };
        TaskItem listed = new() { Project = hidden, ProjectId = hidden.Id, Homes = [new TaskHome { Project = open, ProjectId = open.Id }] };
        TaskItem unknown = new() { Project = hidden, ProjectId = hidden.Id };
        IQueryable<TaskItem> tasks = new[] { inOpen, requested, assigned, followed, listed, unknown }.AsQueryable();

        Assert.Equal([inOpen, requested, assigned], tasks.Where(ART_WORKER.TasksAtHand));
        Assert.Equal([inOpen, requested, assigned, followed, listed], tasks.Where(ART_WORKER.Tasks));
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

    [Fact]
    public void A_task_of_an_unreadable_project_is_read_when_a_readable_one_lists_it_or_owns_or_lists_a_task_above_it()
    {
        Project secret = new() { Id = 1, Visibility = ItemVisibility.Private, TeamId = ENGINEERING };
        Project other = new() { Id = 2, Visibility = ItemVisibility.Private, TeamId = ENGINEERING };
        Project open = new() { Id = 3, TeamId = ENGINEERING };
        TaskItem hidden = TaskOf(secret, secret, other);
        TaskItem listed = TaskOf(secret, secret, open);
        TaskItem owned = TaskOf(open, open);

        Assert.Equal([listed], Read(hidden, listed));
        Assert.Empty(Read(Below(secret, hidden), Below(other, hidden)));
        Assert.Equal(4, Read(Below(secret, listed), Below(other, listed), Below(secret, owned), Below(other, hidden, owned)).Count);
    }

    private static TaskItem TaskOf(Project owner, params Project[] homes) =>
        new() { ProjectId = owner.Id, Project = owner, Homes = homes.Select(home => new TaskHome { ProjectId = home.Id, Project = home }).ToList() };

    private static TaskItem Below(Project owner, params TaskItem[] above)
    {
        TaskItem task = TaskOf(owner);
        task.Ancestors = above.Select(ancestor => new TaskAncestor { Ancestor = ancestor }).ToList();
        return task;
    }

    private static List<TaskItem> Read(params TaskItem[] tasks) => tasks.AsQueryable().Where(ART_WORKER.Tasks).ToList();
}
