using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ProjectDateScreenTests : LocalisedContextBase
{
    private static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");
    private static readonly DateOnly START = new(2026, 11, 2);
    private static readonly DateOnly FIRST_FINISH = new(2026, 11, 30);
    private static readonly DateOnly FINISH = new(2026, 12, 3);
    private static readonly ProjectDates LATE = new(START, FINISH, FIRST_FINISH, IsLate: true);

    public ProjectDateScreenTests()
    {
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    [Theory]
    [InlineData("en", "Start date", "Target finish", "Late", "was {0}")]
    [InlineData("ar", "تاريخ البدء", "موعد الانتهاء المستهدف", "متأخر", "كان {0}")]
    public void A_late_Delivery_project_shows_its_dates_in_its_header_with_the_moved_Target_finish_red_beside_what_it_was(string code, string start,
        string targetFinish, string late, string was)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Dates = LATE });

        IRenderedComponent<ProjectPage> page = Show();

        Assert.Contains(start, page.Find("#project-dates").TextContent);
        Assert.Contains(targetFinish, page.Find("#project-dates").TextContent);
        Assert.Equal(START.ToShortDate(), page.Find("#project-start-date").TextContent.Trim());
        Assert.Equal(FINISH.ToShortDate(), page.Find("#project-target-finish").TextContent.Trim());
        Assert.Contains("text-error", page.Find("#project-target-finish").ClassList);
        Assert.Equal(string.Format(was, FIRST_FINISH.ToShortDate()), page.Find("#project-first-target-finish").TextContent);
        Assert.Equal(late, page.Find("#project-late").TextContent);
        AssertFitsAPhone(page);
    }

    [Fact]
    public void An_editor_moves_the_Target_finish_and_clears_the_start_date_in_place()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Dates = LATE });
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#project-target-finish").Click();
        page.Find("[data-date='2026-12-17']").Click();
        page.Find("#project-start-date-clear").Click();

        ProjectDatesForm[] sent = Server.Sent<IProjectService, ProjectDatesForm>(service => service.SetDatesAsync(default!, default)).ToArray();
        Assert.Equal(2, sent.Length);
        Assert.Equal((DefaultServerAnswers.LAUNCH, (DateOnly?)new DateOnly(2026, 12, 17), true), (sent[0].ProjectId, sent[0].TargetFinish?.Date, sent[0].Start is null));
        Assert.Equal(((DateOnly?)null, true), (sent[1].Start?.Date, sent[1].TargetFinish is null));
        Assert.NotNull(sent[1].Start);
    }

    [Theory]
    [InlineData("en", "The start date cannot be after the Target finish.")]
    [InlineData("ar", "لا يمكن أن يكون تاريخ البدء بعد موعد الانتهاء المستهدف.")]
    public void A_start_after_the_Target_finish_shows_why_it_was_refused(string code, string refusal)
    {
        UseLanguage(code);
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Dates = LATE });
        Server.Refuse<IProjectService>(service => service.SetDatesAsync(default!, default), Application.Refusals.Refusal.ProjectStartAfterTargetFinish);
        IRenderedComponent<ProjectPage> page = Show();

        page.Find("#project-start-date").Click();
        page.Find("[data-date='2026-11-20']").Click();

        Assert.Contains(refusal, page.Find("#project-dates").TextContent);
    }

    [Fact]
    public void A_reader_sees_the_dates_as_text_and_nothing_where_none_are_set_and_a_Backlog_shows_none()
    {
        UseLanguage("en");
        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false, Dates = new ProjectDates(null, FINISH, FINISH, IsLate: false) });
        IRenderedComponent<ProjectPage> reader = Show();

        Assert.Equal("SPAN", reader.Find("#project-target-finish").TagName);
        Assert.Equal("No start date", reader.Find("#project-start-date").TextContent);
        Assert.Empty(reader.FindAll("#project-first-target-finish, #project-late"));

        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { CanEdit = false });
        Assert.Empty(Show().FindAll("#project-dates"));

        DefaultServerAnswers.AnswerProject(Server, DefaultServerAnswers.LAUNCH_DETAIL with { Kind = ProjectKind.Backlog });
        Assert.Empty(Show().FindAll("#project-dates"));
    }

    [Theory]
    [InlineData("en", "Late")]
    [InlineData("ar", "متأخر")]
    public void A_late_project_is_marked_late_in_the_project_list(string code, string late)
    {
        UseLanguage(code);
        Server.Answer<IProjectService, IReadOnlyList<ProjectSummary>>(service => service.GetProjectsAsync(default),
            [DefaultServerAnswers.PROJECTS[0], DefaultServerAnswers.PROJECTS[1] with { IsLate = true }]);

        IRenderedComponent<ProjectsPage> list = Render<ProjectsPage>();

        Assert.Equal([late], list.FindAll("#projects li .project-late").Select(badge => badge.TextContent));
        AssertFitsAPhone(list);
    }

    [Theory]
    [InlineData("en", "set the start date to {0}", "moved the Target finish from {0} to {1}", "cleared the Target finish, which was {0}")]
    [InlineData("ar", "حدّد تاريخ البدء بـ {0}", "نقل موعد الانتهاء المستهدف من {0} إلى {1}", "أزال موعد الانتهاء المستهدف، وكان {0}")]
    public void The_Project_activity_tells_dates_set_moved_and_cleared(string code, string set, string moved, string cleared)
    {
        UseLanguage(code);
        ProjectActivityView[] latest =
        [
            Entry(ProjectActivityKind.TargetFinishMoved, (FINISH, null)),
            Entry(ProjectActivityKind.TargetFinishMoved, (FIRST_FINISH, FINISH)),
            Entry(ProjectActivityKind.StartDateMoved, (null, START)),
        ];

        IRenderedComponent<ProjectActivityList> list = Render<ProjectActivityList>(parameters => parameters
            .Add(activity => activity.ProjectId, DefaultServerAnswers.LAUNCH)
            .Add(activity => activity.Latest, latest));

        Assert.Equal(
        [
            $"Mona Al-Saud {string.Format(cleared, FINISH.ToShortDate())}",
            $"Mona Al-Saud {string.Format(moved, FIRST_FINISH.ToShortDate(), FINISH.ToShortDate())}",
            $"Mona Al-Saud {string.Format(set, START.ToShortDate())}",
        ], list.FindAll(".activity-text").Select(text => text.TextContent.Trim()));
    }

    private static ProjectActivityView Entry(ProjectActivityKind kind, (DateOnly? From, DateOnly? To) dates) =>
        new(MONA, DefaultServerAnswers.POSTED, kind, null, null) { FromDate = dates.From, ToDate = dates.To };

    private IRenderedComponent<ProjectPage> Show() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
}
