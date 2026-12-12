using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Comments;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Application.Intake;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class IntakePageTests : LocalisedContextBase
{
    private readonly StubIntakeService _intake = new();
    private readonly StubTaskService _tasks = new();
    private readonly StubChangeFeed _feed = new();

    public IntakePageTests()
    {
        Services.AddSingleton<IIntakeService>(_intake);
        Services.AddSingleton<ITaskService>(_tasks);
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IProjectService>(new StubProjectService());
        Services.AddSingleton<ITaskHomeService>(new StubTaskHomeService());
        Services.AddSingleton<ICustomFieldService>(new StubCustomFieldService());
        Services.AddSingleton<ITagService>(new StubTagService());
        Services.AddSingleton<IFollowerService>(new StubFollowerService());
        Services.AddSingleton<ICommentService>(new StubCommentService());
        Services.AddSingleton<ITaskActivityService>(new StubTaskActivityService());
        Services.AddSingleton<ITeamService>(new StubTeamService());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
    }

    [Theory]
    [InlineData("en", "Intake", "Requested by Mona Al-Saud", "Suggested assignee: Huda Karim", "Nothing is waiting here.")]
    [InlineData("ar", "طلبات الفريق", "طالب المهمة: Mona Al-Saud", "المُسنَد إليه المقترح: Huda Karim", "لا شيء ينتظر هنا.")]
    public void The_Intake_lists_each_teams_waiting_tasks_under_its_name(string code, string title, string requester, string suggested, string empty)
    {
        UseLanguage(code);

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(["Art", "Characters"], page.FindAll("section[id^=intake-team-] h2").Select(heading => heading.TextContent.Trim()));
        Assert.Equal("Set up the rig", page.Find("#intake-task-21 a").TextContent.Trim());
        Assert.Equal("/teams/1/intake?task=21", page.Find("#intake-task-21 a").GetAttribute("href"));
        Assert.Equal(requester, page.Find("#intake-task-21 .intake-requester").TextContent.Trim());
        Assert.Equal(suggested, page.Find("#intake-task-21 .intake-suggested").TextContent.Trim());
        Assert.Equal(empty, page.Find("#intake-team-2 p").TextContent.Trim());
        AssertFitsAPhone(page);
    }

    [Fact]
    public void A_task_named_in_the_address_opens_beside_the_Intake()
    {
        UseLanguage("en");
        Services.GetRequiredService<NavigationManager>().NavigateTo(IntakePage.PathOf(1, 21));

        IRenderedComponent<IntakePage> page = Show();

        Assert.Equal("Set up the rig", page.Find("#task-pane #task-name").GetAttribute("value"));
    }

    [Fact]
    public async Task A_change_in_a_listed_teams_Intake_reads_the_page_again()
    {
        UseLanguage("en");
        IRenderedComponent<IntakePage> page = Show();
        _intake.Groups[1] = _intake.Groups[1] with { Tasks = [new IntakeRow(22, "Review shots", default, null, null)] };

        await page.InvokeAsync(() => _feed.RaiseAsync(new LiveItem(LiveItemKind.Intake, 2)));

        Assert.Equal("Review shots", page.Find("#intake-task-22 a").TextContent.Trim());
    }

    [Fact]
    public void An_Intake_of_no_team_says_the_team_is_not_found()
    {
        UseLanguage("en");

        IRenderedComponent<IntakePage> page = Render<IntakePage>(parameters => parameters.Add(intake => intake.TeamId, 99));

        Assert.Equal("This team does not exist.", page.Find("h1").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Huda Karim", "Omar Salem · Engineering", "Engineering", "Requested by Mona Al-Saud", "Suggested assignee: Omar Salem")]
    [InlineData("ar", "Huda Karim", "Omar Salem · Engineering", "Engineering", "طالب المهمة: Mona Al-Saud", "المُسنَد إليه المقترح: Omar Salem")]
    public void The_pane_offers_other_teams_and_their_people_and_names_who_asked(string code, string own, string elsewhere, string team, string requester, string suggested)
    {
        UseLanguage(code);
        PersonSummary omar = new(9, "Omar Salem", "omar@alnoor.example");
        _tasks.Destinations.Add(new TeamChoice(5, "Engineering", [omar]));
        _tasks.Tasks[21] = _tasks.Tasks[21] with { AssigneeTeam = new AssigneeTeam(5, "Engineering"), Requester = new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), SuggestedAssignee = omar };

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Equal([own, "Mona Al-Saud", elsewhere], pane.FindAll("#task-assignee option").Skip(1).Select(option => option.TextContent));
        Assert.Equal([team], pane.FindAll("#task-team option").Select(option => option.TextContent));
        Assert.Equal(requester, pane.Find("#task-requester").TextContent.Trim());
        Assert.Equal(suggested, pane.Find("#task-suggested").TextContent.Trim());
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Picking_a_person_of_another_team_or_a_team_sends_it()
    {
        UseLanguage("en");
        _tasks.Destinations.Add(new TeamChoice(5, "Engineering", [new PersonSummary(9, "Omar Salem", "omar@alnoor.example")]));
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        pane.Find("#task-assignee").Change("3");
        pane.Find("#task-team").Change("1");

        Assert.Equal([(9, 5), (null, 5)], _tasks.Assignments.Select(sent => (sent.PersonId, sent.TeamId)));
    }

    [Theory]
    [InlineData("en", "Return to Intake", "Why are you returning it?")]
    [InlineData("ar", "إعادة إلى طلبات الفريق", "لماذا تعيدها؟")]
    public void The_assignee_returns_their_task_with_a_note(string code, string title, string question)
    {
        UseLanguage(code);
        _tasks.Tasks[21] = _tasks.Tasks[21] with { CanReturn = true };
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Equal(title, pane.Find("#return-task-open").TextContent.Trim());
        Assert.Equal(question, pane.Find("label[for=return-note]").TextContent);
        pane.Find("#return-note").Change("Away next week");
        pane.Find("#return-task-form").Submit();

        ReturnTaskForm sent = Assert.Single(_tasks.Returns);
        Assert.Equal((21L, "Away next week"), (sent.TaskId, sent.Note));
    }

    [Fact]
    public void Someone_who_is_not_the_assignee_is_offered_no_return()
    {
        UseLanguage("en");

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 21));

        Assert.Empty(pane.FindAll("#return-task-open"));
    }

    [Fact]
    public void A_subtask_whose_parent_the_person_may_not_read_still_shows()
    {
        UseLanguage("en");
        _tasks.Tasks[41] = _tasks.Tasks[41] with { ParentId = 999 };

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, 41));

        Assert.Equal("Skeleton", pane.Find("#task-name").GetAttribute("value"));
        Assert.Empty(pane.FindAll("#subtask-of"));
        Assert.DoesNotContain(new LiveItem(LiveItemKind.Task, 999), _feed.Watching);
    }

    [Theory]
    [InlineData("en", "sent the task to Engineering's Intake", "returned the task to the Intake: Away")]
    [InlineData("ar", "أرسل المهمة إلى طلبات فريق Engineering", "أعاد المهمة إلى طلبات الفريق: Away")]
    public void The_history_tells_where_a_task_was_sent_and_why_it_came_back(string code, string sent, string returned)
    {
        UseLanguage(code);
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");

        IRenderedComponent<ActivitySentence> first = Render<ActivitySentence>(parameters => parameters
            .Add(sentence => sentence.Entry, new ActivityView(mona, default, Domain.Activity.ActivityKind.AssignedToTeam, null, "Engineering", null)));
        IRenderedComponent<ActivitySentence> second = Render<ActivitySentence>(parameters => parameters
            .Add(sentence => sentence.Entry, new ActivityView(mona, default, Domain.Activity.ActivityKind.ReturnedToIntake, null, "Away", null)));

        Assert.EndsWith(sent, first.Nodes.Aggregate(string.Empty, (text, node) => text + node.TextContent).Trim());
        Assert.EndsWith(returned, second.Nodes.Aggregate(string.Empty, (text, node) => text + node.TextContent).Trim());
    }

    private IRenderedComponent<IntakePage> Show() => Render<IntakePage>(parameters => parameters.Add(page => page.TeamId, 1));
}
