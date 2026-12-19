using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Sections;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class RepeatScreenTests : LocalisedContextBase
{
    private static readonly DateOnly DUE = new(2026, 12, 25);

    public RepeatScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Every week on Sunday, Thursday")]
    [InlineData("ar", "كل أسبوع في")]
    public void The_task_pane_lets_an_editor_change_the_Repeat_and_says_how_the_task_repeats_in_each_language(string code, string words)
    {
        UseLanguage(code);
        Answer(Detail(canEdit: true, new RepeatView(new RepeatPattern(RepeatKind.Weekly, RepeatUnit.Day, 1, [DayOfWeek.Sunday, DayOfWeek.Thursday]), DUE)));

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        Assert.Contains(words, pane.Find("button#task-repeat, #task-repeat").TextContent);
        Assert.Single(pane.FindAll("#change-repeat-open"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Does not repeat")]
    [InlineData("ar", "لا تتكرر")]
    public void An_editor_of_a_task_that_does_not_repeat_is_offered_the_Repeat_and_a_reader_sees_nothing(string code, string none)
    {
        UseLanguage(code);
        Answer(Detail(canEdit: true, null));
        IRenderedComponent<TaskPane> editor = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));
        Assert.Equal(none, editor.Find("#task-repeat").TextContent);

        Answer(Detail(canEdit: false, null));
        Assert.Empty(Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1)).FindAll("#task-repeat"));
    }

    [Fact]
    public void A_reader_sees_how_the_task_repeats_as_text()
    {
        Answer(Detail(canEdit: false, new RepeatView(new RepeatPattern(RepeatKind.Monthly, RepeatUnit.Day, 2, []), DUE)));

        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));

        Assert.Equal("Every 2 months", pane.Find("p#task-repeat").TextContent);
        Assert.Empty(pane.FindAll("#change-repeat-open"));
    }

    [Fact]
    public void The_Repeat_dialog_asks_only_for_what_the_pattern_needs_and_sends_it()
    {
        Answer(Detail(canEdit: true, null));
        IRenderedComponent<TaskPane> pane = Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1));
        Assert.Empty(pane.FindAll("#repeat-interval, #repeat-unit, #change-repeat-form input[type=checkbox]"));

        pane.Find("#repeat-kind").Change("2");
        Assert.Equal(7, pane.FindAll("#change-repeat-form input[type=checkbox]").Count);
        Assert.Empty(pane.FindAll("#repeat-interval, #repeat-unit"));

        pane.Find("#repeat-kind").Change("3");
        Assert.Single(pane.FindAll("#repeat-interval"));
        Assert.Empty(pane.FindAll("#repeat-unit, #change-repeat-form input[type=checkbox]"));

        pane.Find("#repeat-kind").Change("7");
        Assert.Single(pane.FindAll("#repeat-unit"));
        Assert.Single(pane.FindAll("#repeat-interval"));

        Server.Answer<ITaskService>(service => service.ChangeRepeatAsync(default!, default));
        pane.Find("#repeat-interval").Change("3");
        pane.Find("#change-repeat-form").Submit();

        RepeatForm sent = Assert.Single(Server.Sent<ITaskService, RepeatForm>(service => service.ChangeRepeatAsync(default!, default)));
        Assert.Equal((1L, RepeatKind.Custom, 3), (sent.TaskId, sent.Kind, sent.Interval));
    }

    [Theory]
    [InlineData("en", ActivityKind.RepeatChanged, null, "Weekly", "set the Repeat to")]
    [InlineData("ar", ActivityKind.RepeatChanged, null, "Weekly", "عيّن التكرار إلى")]
    [InlineData("en", ActivityKind.RepeatStopped, null, null, "stopped the Repeat")]
    [InlineData("ar", ActivityKind.RepeatStopped, null, null, "أوقف التكرار")]
    [InlineData("en", ActivityKind.CreatedByRepeat, null, "Sketch", "Repeat from")]
    [InlineData("ar", ActivityKind.CreatedByRepeat, null, "Sketch", "بالتكرار من")]
    [InlineData("en", ActivityKind.NextCopyCreated, null, "Sketch", "next copy")]
    [InlineData("ar", ActivityKind.NextCopyCreated, null, "Sketch", "النسخة التالية")]
    public void The_activity_sentence_writes_each_Repeat_entry_in_each_language(string code, ActivityKind kind, string? from, string? to, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters
            .Add(component => component.Entry, new ActivityView(new PersonSummary(1, "Omar", "omar@example.com"), default, kind, from, to, null)));

        Assert.Contains(words, sentence.Markup);
    }

    private void Answer(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private static TaskDetail Detail(bool canEdit, RepeatView? repeat) => new(
        Id: 1,
        ProjectId: 1,
        ProjectName: "Release",
        ParentId: null,
        Name: "Ship feature",
        Description: string.Empty,
        DescriptionHtml: string.Empty,
        Status: WorkStatus.InProgress,
        CanEdit: true,
        SubtaskSections: [new SectionView(null, null, [])],
        Assignee: null,
        CanAssign: false,
        Homes: [],
        Fields: [],
        Tags: [],
        Followers: [],
        IsFollowing: false,
        CanAddToProject: false,
        Dependencies: TaskDependencies.None,
        DueDate: DUE,
        Repeat: repeat,
        CanEditRepeat: canEdit);
}
