using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Search;
using Hasana.Application.Sections;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Dates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class DependencyScreenTests : LocalisedContextBase
{
    private static readonly DependencyView SKETCH = new(7, "Sketch the hero", DependencyType.FinishToStart, true, true);
    private static readonly DependencyView PRIVATE_BLOCKING = new(null, null, DependencyType.FinishToStart, false, false);
    private static readonly DependencyView COLOUR = new(9, "Colour the hero", DependencyType.StartToStart, true, true);

    private readonly List<DateUndoOffer> _offers = [];

    public DependencyScreenTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
    }

    [Theory]
    [InlineData("en", "Dependencies", "Blocked by", "Blocking", "Private task", "Start to start")]
    [InlineData("ar", "الاعتماديات", "بانتظار", "تعترض", "مهمة خاصة", "من البداية إلى البداية")]
    public void The_pane_lists_what_the_task_waits_on_and_what_waits_on_it_in_each_language(string code, string heading, string blockedBy, string blocking, string privateTask, string startToStart)
    {
        UseLanguage(code);
        Answer(Detail(new TaskDependencies([SKETCH, PRIVATE_BLOCKING], [COLOUR], 1)));

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Equal(heading, pane.Find("#task-dependencies-section h3").TextContent.Trim());
        Assert.Equal([blockedBy, blocking], pane.FindAll("#task-dependencies-section h4").Select(title => title.TextContent.Trim()));
        Assert.Equal("Sketch the hero", pane.Find("#blocked-by-open-7").TextContent.Trim());
        Assert.Equal(privateTask, pane.Find("#blocked-by-private").TextContent.Trim());
        Assert.Empty(pane.FindAll("#blocked-by-open-0"));
        Assert.Equal("Colour the hero", pane.Find("#blocking-open-9").TextContent.Trim());
        Assert.Contains(startToStart, pane.Find("#blocking-type-9").TextContent);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void A_task_still_waiting_on_open_tasks_says_how_many_and_one_with_no_dependencies_says_so()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH, PRIVATE_BLOCKING], [], 2)));
        Assert.Equal("Open blocking tasks: 2", ShowPane().Find("#task-waiting-note").TextContent.Trim());

        Answer(Detail(TaskDependencies.None));
        IRenderedComponent<TaskPane> empty = ShowPane();
        Assert.Equal("This task has no dependencies.", empty.Find("#task-no-dependencies").TextContent.Trim());
        Assert.Empty(empty.FindAll("#task-waiting-note"));
    }

    [Fact]
    public void A_reader_who_may_not_change_the_task_cannot_add_retype_or_remove()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH with { CanChange = false }], [], 1)) with { CanEdit = false });

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Empty(pane.FindAll("#add-dependency-open"));
        Assert.Empty(pane.FindAll("#blocked-by-remove-7"));
        Assert.Empty(pane.FindAll("select#blocked-by-type-7"));
        Assert.Contains("Finish to start", pane.Find("#task-blocked-by").TextContent);
    }

    [Fact]
    public void A_reader_who_may_change_only_the_other_task_retypes_and_removes_that_link_but_adds_none_from_this_pane()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH, COLOUR with { CanChange = false }], [], 1)) with { CanEdit = false });

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Empty(pane.FindAll("#add-dependency-open"));
        Assert.NotEmpty(pane.FindAll("#blocked-by-remove-7"));
        Assert.NotEmpty(pane.FindAll("select#blocked-by-type-7"));
        Assert.Empty(pane.FindAll("#blocked-by-remove-9"));
    }

    [Fact]
    public void Retyping_and_removing_a_dependency_send_the_task_the_other_task_and_the_side()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH], [COLOUR], 1)));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("select#blocked-by-type-7").Change("2");
        pane.Find("#blocking-remove-9").Click();

        pane.WaitForAssertion(() =>
        {
            DependencyForm retyped = Assert.Single(Server.Sent<IDependencyService, DependencyForm>(service => service.SetDependencyAsync(default!, default)));
            Assert.Equal((1L, (long?)7, DependencyDirection.BlockedBy, DependencyType.FinishToFinish), (retyped.TaskId, retyped.OtherTaskId, retyped.Direction, retyped.Type));
            DependencyLinkForm removed = Assert.Single(Server.Sent<IDependencyService, DependencyLinkForm>(service => service.RemoveDependencyAsync(default!, default)));
            Assert.Equal((1L, 9L, DependencyDirection.Blocking), (removed.TaskId, removed.OtherTaskId, removed.Direction));
        });
    }

    [Fact]
    public void Adding_a_dependency_searches_for_the_other_task_and_sends_the_side_and_type_picked()
    {
        UseLanguage("en");
        Answer(Detail(TaskDependencies.None));
        Server.Answer<IDependencyService, IReadOnlyList<SearchSuggestion>>(service => service.FindLinkableAsync(default!, default), [new SearchSuggestion(7, "Sketch the hero", "Release")]);
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#dependency-direction").Change("1");
        pane.Find("input#dependency-task-text").Focus();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#dependency-task-pick-7")));
        Assert.Empty(pane.FindAll("#dependency-task-none"));
        LinkableQuery asked = Assert.Single(Server.Sent<IDependencyService, LinkableQuery>(service => service.FindLinkableAsync(default!, default)));
        Assert.Equal((1L, string.Empty), (asked.TaskId, asked.Text));
        pane.Find("#dependency-task-pick-7").Click();
        Assert.Equal("Sketch the hero", pane.Find("#dependency-task-chosen").TextContent.Replace("Chosen:", string.Empty).Trim());
        pane.Find("#dependency-type").Change("1");
        pane.Find("#add-dependency-form").Submit();

        pane.WaitForAssertion(() =>
        {
            DependencyForm sent = Assert.Single(Server.Sent<IDependencyService, DependencyForm>(service => service.SetDependencyAsync(default!, default)));
            Assert.Equal((1L, (long?)7, DependencyDirection.Blocking, DependencyType.StartToStart), (sent.TaskId, sent.OtherTaskId, sent.Direction, sent.Type));
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_dependency_that_shifts_tasks_holds_their_notices_and_offers_to_undo_the_shifts(string code)
    {
        DateChangeResult shifted = new() { UndoToken = Guid.NewGuid(), Shifted = [new ShiftedTask(1, "Ship feature", new DateMove(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 22)), default)] };

        DateUndoOffer offer = AddDependency(code, shifted);

        Assert.Equal(shifted.UndoToken, offer.Change.UndoToken);
        Assert.True(Assert.Single(Server.Sent<IDependencyService, DependencyForm>(service => service.SetDependencyAsync(default!, default))).IsNoticeHeld);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public void A_dependency_that_only_meets_kept_tasks_still_lists_them(string code)
    {
        DateChangeResult kept = new() { Kept = [new KeptTask(1, "Ship feature", ShiftKeptReason.Closed)] };

        DateUndoOffer offer = AddDependency(code, kept);

        Assert.Null(offer.Change.UndoToken);
        Assert.Single(offer.Change.Kept);
    }

    [Fact]
    public void Adding_a_dependency_without_picking_a_task_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        Answer(Detail(TaskDependencies.None));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#add-dependency-form").Submit();

        Assert.Empty(Server.CallsTo<IDependencyService>(service => service.SetDependencyAsync(default!, default)));
    }

    [Fact]
    public void Starting_or_completing_a_task_that_waits_on_open_tasks_asks_first_and_goes_on_when_the_person_says_so()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH], [], 1)) with { Status = WorkStatus.ToDo });
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#pane-complete").Click();

        Assert.Contains("This task still waits on open blocking tasks (1).", pane.Find("#task-status-warning span").TextContent);
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
        pane.Find("#status-cancel").Click();
        Assert.Empty(pane.FindAll("#task-status-warning"));

        pane.Find("#pane-complete").Click();
        Assert.Equal("Complete anyway", pane.Find("#status-anyway").TextContent.Trim());
        pane.Find("#status-anyway").Click();

        pane.WaitForAssertion(() =>
        {
            TaskStatusForm sent = Assert.Single(Server.Sent<ITaskService, TaskStatusForm>(service => service.SetStatusAsync(default!, default)));
            Assert.Equal(WorkStatus.Done, sent.Status);
            Assert.Empty(pane.FindAll("#task-status-warning"));
        });
    }

    [Fact]
    public void Starting_a_task_that_waits_on_open_tasks_asks_first_too()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH], [], 1)) with { Status = WorkStatus.ToDo });
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#task-actions-button").Click();
        pane.Find("#start-task").Click();

        Assert.Equal("Start anyway", pane.Find("#status-anyway").TextContent.Trim());
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default)));
    }

    [Fact]
    public void A_task_that_waits_on_nothing_open_changes_status_without_asking()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH with { IsOpen = false }], [], 0)) with { Status = WorkStatus.ToDo });
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#pane-complete").Click();

        pane.WaitForAssertion(() => Assert.Single(Server.CallsTo<ITaskService>(service => service.SetStatusAsync(default!, default))));
        Assert.Empty(pane.FindAll("#task-status-warning"));
    }

    [Theory]
    [InlineData("en", ActivityKind.BlockingTaskAdded, "Sketch the hero", "made this task wait on “Sketch the hero” (Finish to start)")]
    [InlineData("en", ActivityKind.BlockingTaskTypeChanged, "Sketch the hero", "changed the dependency on “Sketch the hero” (Finish to start)")]
    [InlineData("en", ActivityKind.BlockingTaskRemoved, null, "removed the dependency on “Private task” (Finish to start)")]
    [InlineData("en", ActivityKind.BlockedTaskAdded, "Sketch the hero", "made “Sketch the hero” wait on this task (Finish to start)")]
    [InlineData("en", ActivityKind.BlockedTaskTypeChanged, "Sketch the hero", "changed the dependency of “Sketch the hero” on this task (Finish to start)")]
    [InlineData("en", ActivityKind.BlockedTaskRemoved, null, "removed the dependency of “Private task” on this task (Finish to start)")]
    [InlineData("ar", ActivityKind.BlockingTaskAdded, "Sketch the hero", "جعل هذه المهمة تنتظر «Sketch the hero» (من النهاية إلى البداية)")]
    [InlineData("ar", ActivityKind.BlockedTaskRemoved, null, "أزال اعتماد «مهمة خاصة» على هذه المهمة (من النهاية إلى البداية)")]
    public void The_activity_sentence_writes_each_dependency_change_in_each_language_and_names_an_unreadable_task_as_private(string code, ActivityKind kind, string? name, string words)
    {
        UseLanguage(code);

        IRenderedComponent<ActivitySentence> sentence = Render<ActivitySentence>(parameters => parameters
            .Add(component => component.Entry, new ActivityView(new PersonSummary(1, "Omar", "omar@example.com"), default, kind, nameof(DependencyType.FinishToStart), name, null)));

        Assert.Contains(words, System.Text.RegularExpressions.Regex.Replace(sentence.Markup, "<[^>]+>", string.Empty));
    }

    private void RecordOffer(object? sender, DateUndoOffer offer) => _offers.Add(offer);

    /// <summary>Adds a dependency on Sketch the hero in the pane, the server answering <paramref name="answer" />, and returns what the pane offered.</summary>
    private DateUndoOffer AddDependency(string code, DateChangeResult answer)
    {
        UseLanguage(code);
        Answer(Detail(TaskDependencies.None));
        Server.Answer<IDependencyService, IReadOnlyList<SearchSuggestion>>(service => service.FindLinkableAsync(default!, default), [new SearchSuggestion(7, "Sketch the hero", "Release")]);
        Server.Answer<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), answer);
        _offers.Clear();
        Services.GetRequiredService<IDateUndoOffers>().Offered += RecordOffer;
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("input#dependency-task-text").Focus();
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#dependency-task-pick-7")));
        pane.Find("#dependency-task-pick-7").Click();
        pane.Find("#add-dependency-form").Submit();

        pane.WaitForAssertion(() => Assert.Single(_offers));
        Services.GetRequiredService<IDateUndoOffers>().Offered -= RecordOffer;
        return _offers[0];
    }

    private IRenderedComponent<TaskPane> ShowPane()
    {
        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1)));
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#task-dependencies-section")));
        return pane;
    }

    private void Answer(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private static TaskDetail Detail(TaskDependencies dependencies) => new(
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
        Dependencies: dependencies);
}
