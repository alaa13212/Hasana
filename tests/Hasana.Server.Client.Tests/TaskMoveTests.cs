using Bunit;
using Hasana.Application.People;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>What the open task says of whose step comes next.</summary>
public sealed class TaskMoveTests : LocalisedContextBase
{
    private static readonly PersonSummary OMAR = new(9, "Omar Salem", "omar@alnoor.example");

    [Theory]
    [InlineData("en", "Your move")]
    [InlineData("ar", "دورك")]
    public void The_assignee_reads_that_the_move_is_theirs(string code, string yours)
    {
        UseLanguage(code);

        IRenderedComponent<TaskMove> move = Show(DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = WorkStatus.InProgress }, OMAR.Id);

        Assert.Equal(yours, move.Find("#task-move.is-yours").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Omar Salem’s move")]
    [InlineData("ar", "الدور على Omar Salem")]
    public void Anyone_else_reads_who_has_the_move(string code, string theirs)
    {
        UseLanguage(code);

        IRenderedComponent<TaskMove> move = Show(DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = WorkStatus.InProgress }, OMAR.Id + 1);

        Assert.Equal(theirs, move.Find("#task-move").TextContent.Trim());
        Assert.Empty(move.FindAll(".is-yours"));
    }

    [Fact]
    public void A_task_that_waits_on_another_names_it_even_to_its_assignee()
    {
        UseLanguage("en");
        DependencyView blocking = new(22, "Lobby mockups", DependencyType.FinishToStart, true, true);

        IRenderedComponent<TaskMove> move = Show(
            DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = WorkStatus.ToDo, Dependencies = new TaskDependencies([blocking], [], 1) }, OMAR.Id);

        Assert.Equal("Blocked by Lobby mockups", move.Find("#task-move.is-blocked").TextContent.Trim());
    }

    [Theory]
    [InlineData(WorkStatus.Done)]
    [InlineData(WorkStatus.InReview)]
    public void Nobody_has_the_move_on_a_task_that_is_closed_or_in_review(WorkStatus status)
    {
        UseLanguage("en");

        IRenderedComponent<TaskMove> move = Show(DefaultServerAnswers.BARE_TASK_DETAIL with { Assignee = OMAR, Status = status }, OMAR.Id);

        Assert.Empty(move.FindAll("#task-move"));
    }

    private IRenderedComponent<TaskMove> Show(TaskDetail detail, long readerId) => Render<TaskMove>(parameters => parameters
        .Add(move => move.Detail, detail)
        .AddCascadingValue(new SignedInPerson(readerId, "Reader", false, HasLetterShortcuts: true)));
}
