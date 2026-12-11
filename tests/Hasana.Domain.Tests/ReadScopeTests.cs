using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Tests;

public sealed class ReadScopeTests
{
    private const long PERSON = 7;
    private const long ART = 1;
    private const long ENGINEERING = 2;

    private static readonly ReadScope ART_WORKER = new(PERSON, new ReadReach(false, [ART]));
    private static readonly ReadScope ADMIN = new(PERSON, new ReadReach(true, []));

    [Fact]
    public void A_scope_carries_the_id_of_its_person() => Assert.Equal(PERSON, ART_WORKER.PersonId);

    [Theory]
    [InlineData(ProjectVisibility.Public, ENGINEERING, true)]
    [InlineData(ProjectVisibility.Private, ART, true)]
    [InlineData(ProjectVisibility.Private, ENGINEERING, false)]
    public void A_project_is_read_when_it_is_public_or_its_team_is_one_the_person_works_on(ProjectVisibility visibility, long teamId, bool canRead)
    {
        Project project = new() { Visibility = visibility, TeamId = teamId };

        Assert.Equal(canRead, new[] { project }.AsQueryable().Where(ART_WORKER.Projects).Any());
    }

    [Theory]
    [InlineData(ProjectVisibility.Public, ENGINEERING, true)]
    [InlineData(ProjectVisibility.Private, ART, true)]
    [InlineData(ProjectVisibility.Private, ENGINEERING, false)]
    public void A_task_is_read_when_its_project_is(ProjectVisibility visibility, long teamId, bool canRead)
    {
        TaskItem task = new() { Project = new Project { Visibility = visibility, TeamId = teamId } };

        Assert.Equal(canRead, new[] { task }.AsQueryable().Where(ART_WORKER.Tasks).Any());
    }

    [Fact]
    public void A_workspace_admin_reads_every_project_and_task()
    {
        Project project = new() { Visibility = ProjectVisibility.Private, TeamId = ENGINEERING };
        TaskItem task = new() { Project = project };

        Assert.True(new[] { project }.AsQueryable().Where(ADMIN.Projects).Any());
        Assert.True(new[] { task }.AsQueryable().Where(ADMIN.Tasks).Any());
    }

    [Fact]
    public void A_member_of_a_private_project_reads_it_and_its_tasks_but_not_another_one()
    {
        Project joined = new() { Visibility = ProjectVisibility.Private, TeamId = ENGINEERING, Members = [new ProjectMember { PersonId = PERSON }] };
        Project other = new() { Visibility = ProjectVisibility.Private, TeamId = ENGINEERING, Members = [new ProjectMember { PersonId = PERSON + 1 }] };

        Assert.Equal([joined], new[] { joined, other }.AsQueryable().Where(ART_WORKER.Projects));
        Assert.Equal([joined], new[] { joined, other }.Select(project => new TaskItem { Project = project }).AsQueryable().Where(ART_WORKER.Tasks).Select(task => task.Project));
    }

    [Fact]
    public void A_task_with_no_project_loaded_is_not_read() =>
        Assert.False(new[] { new TaskItem() }.AsQueryable().Where(ADMIN.Tasks).Any());
}
