using System.Linq.Expressions;
using Hasana.Application.Activity;
using Hasana.Application.Calendar;
using Hasana.Application.Comments;
using Hasana.Application.Goals;
using Hasana.Application.Inbox;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Domain.Inbox;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Pages ask the server for all they can at once: a read that needs no other's answer is sent before that answer comes.</summary>
public sealed class PageReadsTests : LocalisedContextBase
{
    private const long GOAL = 1;

    public PageReadsTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
    }

    [Fact]
    public void The_Inbox_asks_for_every_queues_items_at_once()
    {
        Server.Hold<IInboxService, IReadOnlyList<InboxQueueSummary>>(service => service.GetQueuesAsync(default));
        Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));
        Server.Hold<IInboxService, IReadOnlyList<InboxItemView>>(service => service.GetItemsAsync(default, default));

        Render<InboxPage>();

        Assert.Equal(Enum.GetValues<InboxQueue>(), Server.Sent<IInboxService, InboxQueue>(service => service.GetItemsAsync(default, default)).Order());
    }

    [Fact]
    public void A_page_asks_for_its_default_once_and_before_the_calendar_arrives()
    {
        HoldCalendar();

        Render<InboxPage>();

        AssertAsked<ISavedViewService>(service => service.GetDefaultAsync(default!, default));
    }

    [Fact]
    public void The_goals_ask_for_what_a_new_one_may_be_before_the_teams_arrive()
    {
        Server.Hold<ITeamService, TeamList>(service => service.GetTeamsAsync(default));
        Services.GetRequiredService<NavigationManager>().NavigateTo(GoalLink.ORGANISATION);

        Render<GoalsPage>();

        AssertAsked<IGoalService>(service => service.GetChoicesAsync(default));
    }

    [Fact]
    public void A_goal_asks_for_its_parts_before_it_arrives()
    {
        HoldCalendar();
        Server.Hold<IGoalService, GoalDetail>(service => service.GetGoalAsync(0, default));

        Render<GoalPage>(parameters => parameters.Add(page => page.GoalId, GOAL));

        AssertAsked<IGoalService>(service => service.GetGoalAsync(0, default));
        AssertAsked<IGoalConnectionService>(service => service.GetConnectionsAsync(0, default));
        AssertAsked<IGoalProgressService>(service => service.GetProgressAsync(0, default));
        AssertAsked<IGoalStatusUpdateService>(service => service.GetStatusUpdatesAsync(0, default));
    }

    [Fact]
    public void A_team_asks_for_its_projects_before_its_members_arrive()
    {
        HoldCalendar();
        Server.Hold<ITeamService, IReadOnlyList<TeamMember>>(service => service.GetMembersAsync(0, default));

        Render<TeamPage>(parameters => parameters.Add(page => page.TeamId, DefaultServerAnswers.CHARACTERS));

        AssertAsked<IProjectService>(service => service.GetProjectsAsync(default));
    }

    [Fact]
    public void A_task_is_asked_for_before_the_calendar_arrives()
    {
        HoldCalendar();

        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK));

        AssertAsked<ITaskService>(service => service.GetTaskAsync(0, default));
    }

    [Fact]
    public void Whom_and_which_teams_a_task_can_go_to_are_asked_for_at_once()
    {
        Server.Hold<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default));

        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK));

        AssertAsked<ITaskService>(service => service.GetAssignableAsync(0, default));
        AssertAsked<ITaskService>(service => service.GetDestinationsAsync(0, default));
    }

    [Fact]
    public void The_comments_and_the_changes_of_a_task_are_asked_for_at_once()
    {
        Server.Hold<ICommentService, IReadOnlyList<CommentView>>(service => service.GetCommentsAsync(0, default));
        Server.Hold<ITaskActivityService, LatestTaskActivity<ActivityView>>(service => service.GetLatestActivityAsync(0, default));

        Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, DefaultServerAnswers.SETUP_TASK));

        AssertAsked<ICommentService>(service => service.GetCommentsAsync(0, default));
        AssertAsked<ITaskActivityService>(service => service.GetLatestActivityAsync(0, default));
    }

    [Fact]
    public void A_person_is_asked_for_before_the_calendar_arrives()
    {
        HoldCalendar();

        Render<PersonPage>(parameters => parameters.Add(page => page.PersonId, 1));

        AssertAsked<IPersonPageService>(service => service.GetPageAsync(default!, default));
    }

    private void HoldCalendar() => Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));

    private void AssertAsked<TService>(Expression<Func<TService, Task>> call) => Assert.Single(Server.CallsTo(call));
}
