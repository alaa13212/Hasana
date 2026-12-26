using Bunit;
using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What an edit dialog closed without saving shows: what the server has.</summary>
public sealed class DialogAbandonTests : LocalisedContextBase
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;

    private static readonly DateTimeOffset ASKED = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private readonly StubChangeFeed _changes = new();

    public DialogAbandonTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IChangeFeed>(_changes);
    }

    [Fact]
    public async Task A_tag_dialog_closed_unsaved_shows_the_change_made_meanwhile()
    {
        ProjectTagView tag = new(1, "Urgent", TagColour.Red, [], false);
        Server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), [tag]);
        IRenderedComponent<ProjectTags> list = Render<ProjectTags>(parameters => parameters.Add(tags => tags.ProjectId, 5).Add(tags => tags.Settings, DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", CanEdit = true }));
        list.Find("#edit-tag-1-name").Change("Abandoned");
        Server.Answer<ITagService, IReadOnlyList<ProjectTagView>>(service => service.GetProjectTagsAsync(0, default), [tag with { Name = "Renamed" }]);
        await list.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.ProjectTags, 5)));
        Assert.Equal("Abandoned", ValueOf(list, "#edit-tag-1-name"));

        Close(list, "edit-tag-1");

        Assert.Equal("Renamed", ValueOf(list, "#edit-tag-1-name"));
    }

    [Fact]
    public async Task A_field_dialog_closed_unsaved_shows_the_change_made_meanwhile()
    {
        CustomFieldSummary field = new(1, "Notes", CustomFieldKind.Text, []);
        Server.Answer<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default), [field]);
        IRenderedComponent<ProjectFields> list = Render<ProjectFields>(parameters => parameters.Add(fields => fields.ProjectId, 5).Add(fields => fields.Settings, DefaultServerAnswers.LAUNCH_SETTINGS with { TeamName = "Art", CanEdit = true }));
        list.Find("#edit-field-1-name").Change("Abandoned");
        Server.Answer<ICustomFieldService, IReadOnlyList<CustomFieldSummary>>(service => service.GetProjectFieldsAsync(0, default), [field with { Name = "Renamed" }]);
        await list.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.ProjectFields, 5)));

        Close(list, "edit-field-1");

        Assert.Equal("Renamed", ValueOf(list, "#edit-field-1-name"));
    }

    [Fact]
    public void A_section_name_left_with_Escape_shows_the_name_the_section_has()
    {
        IRenderedComponent<SectionHeading> heading = Render<SectionHeading>(parameters => parameters
            .Add(section => section.IdPrefix, "section-").Add(section => section.SectionId, 31).Add(section => section.Name, "Buff")
            .Add(section => section.OwnerId, 1).Add(section => section.CanEdit, true).Add(section => section.Rename, _ => Task.CompletedTask));
        heading.Find("#section-edit-31").Click();
        heading.Find("#section-edit-31-name").Input("Abandoned");
        heading.Render(parameters => parameters.Add(section => section.Name, "Shine"));
        Assert.Equal("Abandoned", ValueOf(heading, "#section-edit-31-name"));

        heading.Find("#section-edit-31-name").KeyDown("Escape");

        Assert.Equal("Shine", heading.Find("#section-edit-31").TextContent.Trim());
    }

    [Fact]
    public async Task A_decision_dialog_closed_unsaved_shows_the_question_asked_now()
    {
        Ask(Decision("Which vendor?") with { CanChange = true });
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#change-7-question").Change("Abandoned");
        Ask(Decision("Which vendor, and when?") with { CanChange = true });
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        Assert.Equal("Abandoned", ValueOf(pane, "#change-7-question"));

        Close(pane, "change-decision-7");
        pane.Find("#change-decision-7-leave").Click();

        Assert.Equal("Which vendor, and when?", ValueOf(pane, "#change-7-question"));
    }

    [Fact]
    public async Task An_untouched_dialog_that_asks_again_follows_the_question_though_it_offers_a_default_date()
    {
        Ask(SentBack("Which vendor?"));
        IRenderedComponent<TaskPane> pane = ShowPane();
        Assert.Equal("Which vendor?", ValueOf(pane, "#again-7-question"));

        Ask(SentBack("Which vendor, and when?"));
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));

        Assert.Equal("Which vendor, and when?", ValueOf(pane, "#again-7-question"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_review_dialog_follows_the_request_untouched_or_closed_unsaved_though_it_seats_required_reviewers(bool isAbandoned)
    {
        Server.Answer<IReviewService, ReviewRequestOptions>(service => service.GetRequestOptionsAsync(0, default),
            new ReviewRequestOptions([DefaultServerAnswers.OMAR, DefaultServerAnswers.SARA], [DefaultServerAnswers.OMAR], [], [], []));
        Review("Video");
        IRenderedComponent<TaskPane> pane = ShowPane();
        pane.Find("#change-review-open").Click();
        if (isAbandoned)
            pane.Find("#review-name-0").Change("Abandoned");

        Review("Audio");
        await pane.InvokeAsync(() => _changes.RaiseAsync(new LiveItem(LiveItemKind.Task, TASK)));
        if (isAbandoned)
        {
            pane.Find("#change-review-cancel").Click();
            pane.Find("#change-review-leave").Click();
            pane.Find("#change-review-open").Click();
        }

        Assert.Equal("Audio", ValueOf(pane, "#review-name-0"));
    }

    private static void Close<TComponent>(IRenderedComponent<TComponent> screen, string dialogId) where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        screen.Find($"dialog#{dialogId}").TriggerEvent("onclose", EventArgs.Empty);

    private static string ValueOf<TComponent>(IRenderedComponent<TComponent> screen, string field) where TComponent : Microsoft.AspNetCore.Components.IComponent =>
        screen.Find(field).GetAttribute("value") ?? string.Empty;

    private static DecisionRequestView Decision(string question) => new(7, 3, true, true, true, false,
        [new DecisionRoundView(1, new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), DefaultServerAnswers.SARA, question, string.Empty, new(new DateOnly(2026, 12, 3), 2), [], ASKED)]);

    private static DecisionRequestView SentBack(string question)
    {
        DecisionRequestView asked = Decision(question);
        return asked with { CanAskAgain = true, IsWaiting = false, Rounds = [asked.Rounds[0] with { Outcome = DecisionOutcome.RevisionAsked }] };
    }

    private void Ask(DecisionRequestView decision) =>
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with { DecisionRequests = [decision] });

    private void Review(string deliverable)
    {
        DeliverableView view = new(5, deliverable, false, ApprovalRule.All, ReviewOutcome.Pending, false, 0, 1, [new ReviewerView(DefaultServerAnswers.SARA)], [DefaultServerAnswers.SARA],
            [new ReviewRoundView(1, new PersonSummary(8, "Mona Al-Saud", "mona@alnoor.example"), ASKED, [])]);
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), DefaultServerAnswers.SETUP_TASK_DETAIL with
        {
            Status = WorkStatus.InReview,
            Review = new WorkReviewView(ReviewOutcome.Pending, false, [view]) { CanChange = true },
        });
    }

    private IRenderedComponent<TaskPane> ShowPane() => Render<TaskPane>(parameters => parameters.Add(pane => pane.TaskId, TASK));
}
