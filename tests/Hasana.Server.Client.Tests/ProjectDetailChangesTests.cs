using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectDetailChangesTests
{
    private static readonly ProjectDetail PROJECT = DefaultServerAnswers.LAUNCH_DETAIL with
    {
        Sections = [new SectionView(null, null, [Row(1), Row(2)]), new SectionView(10, "Ten", [Row(3), Row(4)]), new SectionView(20, "Twenty", [])],
    };

    [Theory]
    [InlineData(1, 10, 4, false, "2|3,1,4|")]
    [InlineData(1, 10, 4, true, "2|3,4,1|")]
    [InlineData(1, 20, null, false, "2|3,4|1")]
    [InlineData(4, null, 1, false, "4,1,2|3|")]
    [InlineData(1, null, 2, true, "2,1|3,4|")]
    [InlineData(1, 99, null, false, "1,2|3,4|")]
    [InlineData(9, 10, 3, false, "1,2|3,4|")]
    public void A_moved_task_stands_beside_its_neighbour(long taskId, int? sectionId, int? neighbourId, bool isAfter, string expected)
    {
        MoveTaskForm form = new() { TaskId = taskId, SectionId = sectionId, NeighbourId = neighbourId, IsAfterNeighbour = isAfter };

        Assert.Equal(expected, Text(PROJECT.WithTasksMoved([taskId], form)));
    }

    [Fact]
    public void Tasks_moved_together_keep_their_order_and_a_sort_keeps_its_own()
    {
        MoveTaskForm form = new() { SectionId = 20 };

        Assert.Equal("2|3|1,4", Text(PROJECT.WithTasksMoved([4, 1], form)));
        Assert.Equal("1,2|3,4|", Text((PROJECT with { Sort = TaskSort.DueDate }).WithTasksMoved([4, 1], form)));
    }

    [Theory]
    [InlineData(20, -1, "none,20,10")]
    [InlineData(10, 1, "none,20,10")]
    [InlineData(10, -3, "none,10,20")]
    [InlineData(10, 9, "none,20,10")]
    public void A_moved_section_stays_after_the_tasks_in_none(long sectionId, int places, string expected) =>
        Assert.Equal(expected, string.Join(',', PROJECT.WithSectionMoved(new MoveSectionForm { SectionId = sectionId, Places = places }).Sections.Select(section => section.Id?.ToString() ?? "none")));

    [Fact]
    public void A_task_being_added_stands_last_in_its_section()
    {
        ProjectDetail added = PROJECT.WithTaskAdded(10, TaskRow.BeingAdded(-1, "New"));

        Assert.Equal("1,2|3,4,-1|", Text(added));
        Assert.True(added.Sections[1].Tasks[^1].IsBeingAdded);
    }

    private static TaskRow Row(long id) => new(id, $"Task {id}", WorkStatus.ToDo, 0);

    private static string Text(ProjectDetail project) => string.Join('|', project.Sections.Select(section => string.Join(',', section.Tasks.Select(task => task.Id))));
}
