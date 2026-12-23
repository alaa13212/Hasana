using System.Globalization;
using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Sections;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.Tests.Extensions;

namespace Hasana.Server.Client.Tests;

public sealed class StartDateScreenTests : LocalisedContextBase
{
    private static readonly DateOnly START = new(2026, 12, 21);
    private static readonly DateOnly DUE = new(2026, 12, 25);

    public StartDateScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Start date")]
    [InlineData("ar", "تاريخ البدء")]
    public void The_due_date_of_the_pane_shows_the_start_date_and_picks_both_in_each_language(string code, string label)
    {
        UseLanguage(code);
        Answer(Detail(canEditStartDate: true) with { CanEditDueDate = true });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        Assert.Equal($"{START.ToString("d", CultureInfo.CurrentCulture)} – {DUE.ToString("d", CultureInfo.CurrentCulture)}", pane.Find("button#task-due-date [title]").GetAttribute("title"));
        pane.Find("button#task-due-date").Click();
        Assert.Contains(label, pane.Find("#task-due-date-start").TextContent);
        Assert.Contains(START.ToString("d", CultureInfo.CurrentCulture), pane.Find("#task-due-date-start").TextContent);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_reader_who_may_not_change_the_dates_sees_the_start_date_as_text()
    {
        Answer(Detail(canEditStartDate: false));

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        Assert.Equal($"{START.ToString("d", CultureInfo.CurrentCulture)} – {DUE.ToString("d", CultureInfo.CurrentCulture)}", pane.Find("span#task-due-date").GetAttribute("title"));
        Assert.Empty(pane.FindAll("button#task-due-date"));
    }

    [Fact]
    public void A_milestone_s_date_takes_no_start_date()
    {
        Answer(Detail(canEditStartDate: false, hasStart: false) with { CanEditDueDate = true, DueDate = null, IsMilestone = true });
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("button#task-due-date").Click();

        Assert.Empty(pane.FindAll("#task-due-date-start"));
    }

    [Fact]
    public void A_start_date_is_added_to_or_cleared_from_the_due_date_which_stays()
    {
        Answer(Detail(canEditStartDate: true) with { CanEditDueDate = true });
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult());
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("button#task-due-date").Click();
        pane.Find("#task-due-date-start").Click();
        pane.Find("#task-due-date-menu button[data-date='2026-12-22']").Click();
        pane.Find("button#task-due-date").Click();
        pane.Find("#task-due-date-start-clear").Click();

        Assert.Equal([(new DateOnly(2026, 12, 22), null), (null, null)],
            Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default)).Select(sent => (sent.Start!.Date, sent.Due)));
    }

    [Fact]
    public void A_start_date_after_the_due_date_waits_for_a_new_due_date_and_both_are_saved_together()
    {
        Answer(Detail(canEditStartDate: true) with { CanEditDueDate = true });
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult());
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("button#task-due-date").Click();
        pane.Find("#task-due-date-start").Click();
        pane.Find("#task-due-date-menu button[data-date='2026-12-28']").Click();
        Assert.Empty(Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default)));
        pane.Find("#task-due-date-menu button[data-date='2026-12-30']").Click();

        ChangeDatesForm sent = Assert.Single(Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default)));
        Assert.Equal((new DateOnly(2026, 12, 28), new DateOnly(2026, 12, 30)), (sent.Start!.Date, sent.Due!.Date));
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void The_project_list_shows_the_start_date_before_the_due_date(string code)
    {
        UseLanguage(code);
        TaskRow row = new(1, "Task", WorkStatus.InProgress, 0, null, false, false, DUE, StartDate: START);
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            new ProjectDetail(1, "Release", ProjectKind.Delivery, ItemVisibility.Public, 1, "Team", true, TaskFilter.All, 14, null, [new SectionView(null, null, [row])]));

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(component => component.ProjectId, 1));

        string text = page.Markup;
        Assert.True(text.IndexOf(START.ToString("d", CultureInfo.CurrentCulture), StringComparison.Ordinal) < text.IndexOf(DUE.ToString("d", CultureInfo.CurrentCulture), StringComparison.Ordinal));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "set the Start date to")]
    [InlineData("ar", "عيّن تاريخ البدء إلى")]
    public void The_activity_sentence_writes_a_start_date_change_in_each_language(string code, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters
            .Add(component => component.Entry, new ActivityView(new PersonSummary(1, "Omar", "omar@example.com").AsActor(), default, ActivityKind.StartDateChanged, null, "2026-12-21", null)));

        Assert.Contains(words, sentence.Markup);
        Assert.Contains(START.ToString("d", CultureInfo.CurrentCulture), sentence.Markup);
    }

    [Fact]
    public void Picking_a_due_date_in_the_pane_saves_it_at_once_holding_the_notices()
    {
        Answer(Detail(canEditStartDate: true) with { CanEditDueDate = true });
        Server.Answer<ITaskDateService, DateChangeResult>(service => service.ChangeDatesAsync(default!, default), new DateChangeResult());
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        pane.Find("button#task-due-date").Click();
        pane.Find("#task-due-date-menu button[data-date='2026-12-28']").Click();

        ChangeDatesForm sent = Assert.Single(Server.Sent<ITaskDateService, ChangeDatesForm>(service => service.ChangeDatesAsync(default!, default)));
        Assert.Equal((new DateOnly(2026, 12, 28), true, null), (sent.Due!.Date, sent.IsNoticeHeld, sent.Start));
    }

    private void Answer(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private static TaskDetail Detail(bool canEditStartDate, bool hasStart = true) =>
        DefaultServerAnswers.BARE_TASK_DETAIL with { DueDate = DUE, StartDate = hasStart ? START : null, CanEditStartDate = canEditStartDate };
}
