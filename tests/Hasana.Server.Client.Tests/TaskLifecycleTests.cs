using Bunit;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>The stages of a task's way above its name, and widening the pane they stand in.</summary>
public sealed class TaskLifecycleTests : LocalisedContextBase
{
    private const string WIDTH_ID = "#task-pane-width";

    private static readonly TaskDetail PLAIN = DefaultServerAnswers.SETUP_TASK_DETAIL with { AssigneeTeam = null, Assignee = DefaultServerAnswers.SARA };

    private static readonly TaskDetail TEAMED = PLAIN with { AssigneeTeam = new AssigneeTeam(5, "Art") };

    [Theory]
    [InlineData("en", WorkStatus.ToDo, "[To do] In progress Done")]
    [InlineData("en", WorkStatus.InProgress, "+To do [In progress] Done")]
    [InlineData("en", WorkStatus.Done, "+To do +In progress [Done]")]
    [InlineData("ar", WorkStatus.InProgress, "+للتنفيذ [قيد التنفيذ] تم")]
    public void A_task_on_the_simple_path_has_three_stages(string code, WorkStatus status, string stages)
    {
        UseLanguage(code);

        Assert.Equal(stages, StagesOf(PLAIN with { Status = status }));
    }

    [Theory]
    [InlineData(WorkStatus.InReview, "+Intake +In progress [In review] Approved")]
    [InlineData(WorkStatus.AwaitingDecision, "+Intake +In progress [Awaiting decision] Approved")]
    [InlineData(WorkStatus.ChangesRequested, "+Intake +In progress [Changes requested] Approved")]
    [InlineData(WorkStatus.Approved, "+Intake +In progress +In review [Approved]")]
    [InlineData(WorkStatus.Rejected, "Intake In progress In review [Rejected]")]
    public void A_task_on_the_review_path_has_four_stages(WorkStatus status, string stages) => Assert.Equal(stages, StagesOf(TEAMED with { Status = status }));

    [Fact]
    public void A_task_that_waits_in_an_Intake_is_at_its_first_stage() =>
        Assert.Equal("[Intake] In progress In review Approved", StagesOf(TEAMED with { Status = WorkStatus.ToDo, Assignee = null }));

    [Fact]
    public void A_reviewed_task_that_never_had_a_team_was_in_no_Intake() =>
        Assert.Equal("+To do [In progress] In review Approved", StagesOf(PLAIN with { Status = WorkStatus.InProgress, Review = new WorkReviewView(ReviewOutcome.Pending, false, []) }));

    [Theory]
    [InlineData("en", "Expand pane", "Restore pane width")]
    [InlineData("ar", "توسيع اللوحة", "استعادة عرض اللوحة")]
    public async Task The_pane_stays_wide_from_one_task_to_the_next(string code, string expand, string restore)
    {
        UseLanguage(code);
        IRenderedComponent<TaskPane> pane = Show(PLAIN);
        Assert.Equal(expand, pane.Find(WIDTH_ID).GetAttribute("aria-label"));

        await pane.Find(WIDTH_ID).ClickAsync();
        Assert.Contains("is-expanded", pane.Find("#task-pane").ClassList);

        IRenderedComponent<TaskPane> next = Show(TEAMED);
        Assert.Equal(restore, next.Find(WIDTH_ID).GetAttribute("aria-label"));

        await next.Find(WIDTH_ID).ClickAsync();
        Assert.DoesNotContain("is-expanded", next.Find("#task-pane").ClassList);
        AssertFitsAPhone(next);
    }

    /// <summary>The stages the pane of <paramref name="task" /> shows, with those it is past after a plus and the one it is at in brackets.</summary>
    private string StagesOf(TaskDetail task) => string.Join(' ', Show(task).FindAll("#task-lifecycle > li").Select(stage =>
        stage.GetAttribute("aria-current") == "step" ? $"[{stage.TextContent.Trim()}]" : $"{(stage.ClassList.Contains("is-past") ? "+" : null)}{stage.TextContent.Trim()}"));

    private IRenderedComponent<TaskPane> Show(TaskDetail task)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), task);
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(page => page.TaskId, task.Id));
        pane.WaitForElement(".task-pane-title");
        return pane;
    }
}
