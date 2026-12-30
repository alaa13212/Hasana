using Bunit;
using Hasana.Application.Activity;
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

public sealed class RequestedAndDueDatesTests : LocalisedContextBase
{
    private static readonly DateOnly REQUESTED = new(2026, 12, 20);
    private static readonly DateOnly ORIGINAL = new(2026, 12, 18);
    private static readonly DateOnly DUE = new(2026, 12, 25);

    public RequestedAndDueDatesTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Requested date", "Due date", "Original due date", "Pushes", "Shift pushes", "Late")]
    [InlineData("ar", "التاريخ المطلوب", "تاريخ الاستحقاق", "تاريخ الاستحقاق الأصلي", "مرات التأجيل", "مرات الإزاحة", "متأخرة")]
    public void Task_pane_shows_dates_and_both_push_counts_in_each_language(
        string code,
        string requestedLabel,
        string dueLabel,
        string originalLabel,
        string pushesLabel,
        string shiftPushesLabel,
        string lateLabel)
    {
        UseLanguage(code);
        TaskDetail detail = DefaultServerAnswers.BARE_TASK_DETAIL with
        {
            RequestedDate = REQUESTED,
            DueDate = DUE,
            OriginalDueDate = ORIGINAL,
            PushCount = 2,
            ShiftPushCount = 3,
            CanEditRequestedDate = true,
            CanEditDueDate = true,
            IsLate = true,
        };
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default),
            new OrganisationSettings { DueDateReasonPresets = ["Waiting on client"] });

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        string text = pane.Markup;
        Assert.Contains(requestedLabel, text);
        Assert.Contains(dueLabel, text);
        Assert.Contains(originalLabel, text);
        Assert.Contains(pushesLabel, text);
        Assert.Contains(shiftPushesLabel, text);
        Assert.Contains(lateLabel, text);
        Assert.Contains(Written(ORIGINAL), text);
        Assert.Contains(Written(DUE), text);
        Assert.Contains(code == "en" ? "2" : "مرتين", pane.Find("#task-push-count").TextContent);
        Assert.Contains("3", pane.Find("#task-shift-push-count").TextContent);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", 1, "Pushed once", "Shifted once")]
    [InlineData("en", 11, "Pushed 11 times", "Shifted 11 times")]
    [InlineData("ar", 1, "أُجِّل مرة واحدة", "أُزيح مرة واحدة")]
    [InlineData("ar", 11, "أُجِّل 11 مرة", "أُزيح 11 مرة")]
    public void The_push_counts_are_said_in_the_plural_of_each_language(string code, int count, string pushed, string shifted)
    {
        UseLanguage(code);

        IRenderedComponent<PushCountBadges> badges = Render<PushCountBadges>(parameters => parameters.Add(component => component.PushCount, count).Add(component => component.ShiftPushCount, count));

        Assert.Equal([pushed, shifted], badges.FindAll(".badge").Select(badge => badge.TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "Pushed 2 times", "Shifted 3 times")]
    [InlineData("ar", "أُجِّل مرتين", "أُزيح 3 مرات")]
    public void Project_list_shows_due_original_and_both_push_counts(string code, string pushedText, string shiftedText)
    {
        UseLanguage(code);
        TaskRow row = new(1, "Task", WorkStatus.InProgress, 0, null, false, false, DUE, ORIGINAL, 2, 3, IsLate: true);
        Server.Answer<IProjectService, ProjectDetail>(service => service.GetProjectAsync(default!, default),
            new ProjectDetail(1, "Release", ProjectKind.Delivery, ItemVisibility.Public, 1, "Team", true,
                TaskFilter.All, 14, null, [new SectionView(null, null, [row])]));

        IRenderedComponent<ProjectPage> page = Render<ProjectPage>(parameters => parameters.Add(component => component.ProjectId, 1));

        string text = page.Markup;
        Assert.Contains(Written(DUE), text);
        Assert.Contains(Written(ORIGINAL), text);
        Assert.Contains(pushedText, text);
        Assert.Contains(shiftedText, text);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void Activity_sentence_formats_due_date_change_with_reason(string code)
    {
        UseLanguage(code);
        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters
            .Add(component => component.Entry, new ActivityView(
                new Application.People.PersonSummary(1, "Omar", "omar@example.com").AsActor(),
                default,
                ActivityKind.DueDateChanged,
                "2026-12-20",
                "2026-12-25",
                null,
                "Waiting on client")));

        string text = sentence.Markup;
        Assert.Contains(Written(new DateOnly(2026, 12, 20)), text);
        Assert.Contains(Written(new DateOnly(2026, 12, 25)), text);
        Assert.Contains("Waiting on client", text);
    }

    [Theory]
    [InlineData("en", "moved the Due date back from", "by changing their verdict")]
    [InlineData("ar", "إعادة تاريخ الاستحقاق من", "بتغيير القرار")]
    public void Activity_sentence_of_a_Due_date_put_back_says_a_changed_verdict_did_it(string code, string moved, string by)
    {
        UseLanguage(code);

        string sentence = TextOf(RenderShift(ActivityKind.DueDatePutBack, null));

        Assert.Contains(moved, sentence);
        Assert.Contains(by, sentence);
    }

    [Theory]
    [InlineData("en", "shifted the Due date from", "because “Sketch the hero” moved", "Private task")]
    [InlineData("ar", "أزاح تاريخ الاستحقاق من", "لأن «Sketch the hero» تأخرت", "مهمة خاصة")]
    public void Activity_sentence_names_the_task_moved_by_hand_behind_a_shift_or_Private_task(string code, string shifted, string because, string privateTask)
    {
        UseLanguage(code);

        string named = ShiftSentence("Sketch the hero");
        string hidden = ShiftSentence(null);

        Assert.Contains(shifted, named);
        Assert.Contains(because, named);
        Assert.Contains(Written(new DateOnly(2026, 12, 25)), named);
        Assert.Contains(privateTask, hidden);
        Assert.DoesNotContain("Sketch", hidden);
    }

    [Theory]
    [InlineData("en", "because it now waits on “Sketch the hero”")]
    [InlineData("ar", "لأنها صارت تنتظر «Sketch the hero»")]
    public void Activity_sentence_of_a_shift_by_a_new_dependency_says_so_and_links_the_blocking_task(string code, string because)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = RenderShift(ActivityKind.DueDateShiftedByLink, "Sketch the hero");

        Assert.Contains(because, TextOf(sentence));
        Assert.Equal(Home.PathOf(7), sentence.FindAll("a.link")[1].GetAttribute("href"));
        Assert.Single(RenderShift(ActivityKind.DueDateShiftedByLink, null).FindAll("a"));
    }

    private string ShiftSentence(string? blocking) => TextOf(RenderShift(ActivityKind.DueDateShifted, blocking));

    private IRenderedComponent<ActivitySentence> RenderShift(ActivityKind kind, string? blocking) =>
        Render<ActivitySentence>(parameters => parameters.Add(component => component.Entry, new ActivityView(
            new Application.People.PersonSummary(1, "Omar", "omar@example.com").AsActor(), default, kind, "2026-12-20", "2026-12-25", null, blocking, ReasonTaskId: blocking is null ? null : 7)));

    private static string TextOf(IRenderedComponent<ActivitySentence> sentence) => sentence.Nodes.Select(node => node.TextContent).Aggregate(string.Empty, string.Concat);
}
