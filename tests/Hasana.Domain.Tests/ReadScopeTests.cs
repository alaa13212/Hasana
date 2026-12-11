using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Domain.Tests;

public sealed class ReadScopeTests
{
    private const long ART = 1;
    private const long ENGINEERING = 2;

    private static readonly ReadScope ART_WORKER = new([ART]);

    [Theory]
    [InlineData(ProjectVisibility.Workspace, ENGINEERING, true)]
    [InlineData(ProjectVisibility.Private, ART, true)]
    [InlineData(ProjectVisibility.Private, ENGINEERING, false)]
    public void A_project_is_read_when_it_is_public_or_its_team_is_one_the_person_works_on(ProjectVisibility visibility, long teamId, bool canRead)
    {
        Project project = new() { Visibility = visibility, TeamId = teamId };

        Assert.Equal(canRead, ART_WORKER.CanRead(project));
        Assert.Equal(canRead, new[] { project }.AsQueryable().Where(ART_WORKER.Projects).Any());
    }

    [Theory]
    [InlineData(ProjectVisibility.Workspace, ENGINEERING, true)]
    [InlineData(ProjectVisibility.Private, ART, true)]
    [InlineData(ProjectVisibility.Private, ENGINEERING, false)]
    public void A_task_is_read_when_its_project_is(ProjectVisibility visibility, long teamId, bool canRead)
    {
        TaskItem task = new() { Project = new Project { Visibility = visibility, TeamId = teamId } };

        Assert.Equal(canRead, ART_WORKER.CanRead(task));
        Assert.Equal(canRead, new[] { task }.AsQueryable().Where(ART_WORKER.Tasks).Any());
    }
}
