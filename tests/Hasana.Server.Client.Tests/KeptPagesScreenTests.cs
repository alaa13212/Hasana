using Bunit;
using Hasana.Application.Goals;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a page shows before the server answers when it, or only its name, was seen before, and what a page that was left still says.</summary>
public sealed class KeptPagesScreenTests : ProjectPageContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private IKnownNames Names => Services.GetRequiredService<IKnownNames>();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public KeptPagesScreenTests() => UseLanguage("en");

    [Fact]
    public void A_team_opened_again_shows_its_members_before_the_server_answers()
    {
        ShowTeam().WaitForElement("#members li");
        Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));
        Server.Hold<ITeamService, IReadOnlyList<TeamMember>>(service => service.GetMembersAsync(0, default));

        Assert.NotEmpty(ShowTeam().FindAll("#members li"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_page_whose_link_was_pressed_shows_its_name_while_it_is_read(string code)
    {
        UseLanguage(code);
        Navigation.NavigateTo(TeamPage.RouteOf(DefaultServerAnswers.CHARACTERS));
        Names.Note(TeamPage.RouteOf(DefaultServerAnswers.CHARACTERS), "Characters");
        Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));

        IRenderedComponent<TeamPage> page = ShowTeam();

        Assert.Contains("Characters", page.Find("h1").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_task_opened_from_its_row_shows_what_the_row_said_while_it_is_read(string code)
    {
        UseLanguage(code);
        TaskRow row = new(TASK, "Set up the rig", WorkStatus.InProgress, 0, MONA, DueDate: new DateOnly(2026, 12, 10));
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [row])] });
        Show().WaitForElement($"#task-{TASK}");
        TaskCompletionSource<TaskDetail> reading = Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        IRenderedComponent<TaskPane> pane = ShowTask();

        Assert.Equal("Set up the rig", pane.Find("#known-task-name").TextContent);
        Assert.Contains(MONA.Name, pane.Find("#known-task").TextContent, StringComparison.Ordinal);
        Assert.NotEmpty(pane.FindAll("#known-task-date"));
        AssertFitsAPhone(pane);
        reading.SetResult(DefaultServerAnswers.SETUP_TASK_DETAIL);
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#task-name")));
        Assert.Empty(pane.FindAll("#known-task, #known-task-name"));
    }

    [Fact]
    public void A_task_without_an_assignee_team_or_date_keeps_their_rows_while_it_is_read()
    {
        TaskRow row = new(TASK, "Set up the rig", WorkStatus.InProgress, 0);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Sections = [new SectionView(null, null, [row])] });
        Show().WaitForElement($"#task-{TASK}");
        Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        IRenderedComponent<TaskPane> pane = ShowTask();

        Assert.Equal(3, pane.FindAll("#known-task .task-property").Count);
        Assert.Contains("Unassigned", pane.Find("#known-task").TextContent, StringComparison.Ordinal);
        Assert.Contains("No team", pane.Find("#known-task").TextContent, StringComparison.Ordinal);
        Assert.Contains("No due date", pane.Find("#known-task-date").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_task_opened_again_shows_whole_while_it_is_read()
    {
        ShowTask().WaitForElement("#task-name");
        Server.Hold<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default));

        Assert.NotEmpty(ShowTask().FindAll("#task-name"));
    }

    [Fact]
    public async Task A_change_refused_after_its_page_was_left_is_said_on_the_page_that_shows_then()
    {
        TaskCompletionSource<string> said = new();
        Services.GetRequiredService<IShortcuts>().Said += Hear;
        TaskCompletionSource<object?> deleting = Server.Hold<IGoalService>(service => service.DeleteAsync(0, default));
        Server.Answer<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default), DefaultServerAnswers.GROWTH_DETAIL with { CanDelete = true });
        IRenderedComponent<GoalPage> page = RenderSignedIn<GoalPage>(DefaultServerAnswers.ADMIN);
        await page.WaitForElement("#goal-actions-button").ClickAsync();
        page.Find("#delete-goal-confirm").Click();
        Assert.Contains("/goals/", Navigation.Uri, StringComparison.Ordinal);

        await page.InvokeAsync(() => page.Instance.DisposeAsync().AsTask());
        deleting.SetException(new RefusedException(Refusal.GoalDeleteNotAllowed));

        Assert.Contains("Only the lead of the goal’s team", await said.Task.WaitAsync(Xunit.TestContext.Current.CancellationToken), StringComparison.Ordinal);

        void Hear(object? sender, string words) => said.SetResult(words);
    }

    private IRenderedComponent<TeamPage> ShowTeam() => Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, DefaultServerAnswers.CHARACTERS));

    private IRenderedComponent<TaskPane> ShowTask() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK).AddCascadingValue(DefaultServerAnswers.ADMIN));
}
