using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Tests.Extensions;
using Hasana.Server.Client.Undo;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class DependencyScreenTests : LocalisedContextBase
{
    private static readonly DependencyView SKETCH = new(7, "Sketch the hero", DependencyType.FinishToStart, true, true);
    private static readonly DependencyView PRIVATE_BLOCKING = new(null, null, DependencyType.FinishToStart, false, false);
    private static readonly DependencyView COLOUR = new(9, "Colour the hero", DependencyType.StartToStart, true, true);

    private readonly List<UndoOffer> _offers = [];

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
        Assert.Equal(privateTask, pane.Find("#task-blocked-by span.dependency-name").TextContent.Trim());
        Assert.Empty(pane.FindAll("#blocked-by-open-0"));
        Assert.Equal("Colour the hero", pane.Find("#blocking-open-9").TextContent.Trim());
        Assert.Contains(startToStart, pane.Find("#blocking-type-9").TextContent);
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Private task")]
    [InlineData("ar", "مهمة خاصة")]
    public void Two_private_dependencies_in_the_same_state_both_show(string code, string privateTask)
    {
        UseLanguage(code);
        Answer(Detail(new TaskDependencies([SKETCH, PRIVATE_BLOCKING, PRIVATE_BLOCKING], [PRIVATE_BLOCKING, PRIVATE_BLOCKING], 1)));

        IRenderedComponent<TaskPane> pane = ShowPane();
        Answer(Detail(new TaskDependencies([PRIVATE_BLOCKING, PRIVATE_BLOCKING], [PRIVATE_BLOCKING, PRIVATE_BLOCKING], 0)));
        pane.Find("#blocked-by-remove-7").Click();

        pane.WaitForAssertion(() =>
        {
            Assert.Equal([privateTask, privateTask], pane.FindAll("#task-blocked-by .dependency-name").Select(name => name.TextContent.Trim()));
            Assert.Equal([privateTask, privateTask], pane.FindAll("#task-blocking .dependency-name").Select(name => name.TextContent.Trim()));
        });
        string[] ids = pane.FindAll("#task-dependencies-section [id]").Select(element => element.Id!).ToArray();
        Assert.Equal(ids.Distinct(), ids);
    }

    [Fact]
    public async Task Adding_a_dependency_the_task_already_has_shows_it_once()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH], [], 1)));
        Server.Answer<IDependencyService, IReadOnlyList<SearchSuggestion>>(service => service.FindLinkableAsync(default!, default), [new SearchSuggestion(7, "Sketch the hero", "Release")]);
        TaskCompletionSource<DateChangeResult> answer = Server.HoldNext<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#add-dependency").Click();
        Task adding = pane.WaitForElement("#add-dependency-option-0").ClickAsync();

        pane.WaitForAssertion(() => Assert.Single(pane.FindAll("#task-blocked-by .dependency-name")));
        answer.SetResult(new DateChangeResult());
        await adding;
    }

    [Fact]
    public void A_task_still_waiting_on_open_tasks_marks_them_and_one_with_no_dependencies_only_offers_one()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH, PRIVATE_BLOCKING], [], 2)));
        Assert.Single(ShowPane().FindAll("#task-blocked-by.is-waiting"));

        Answer(Detail(new TaskDependencies([SKETCH with { IsOpen = false }], [], 0)));
        Assert.Empty(ShowPane().FindAll("#task-blocked-by.is-waiting"));

        Answer(Detail(TaskDependencies.None));
        IRenderedComponent<TaskPane> empty = ShowPane();
        Assert.Empty(empty.FindAll("#task-dependencies-section"));
        Assert.Single(empty.FindAll("#task-addable #add-dependency"));
    }

    [Fact]
    public void A_reader_who_may_not_change_the_task_cannot_add_retype_or_remove()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH with { CanChange = false }], [], 1)) with { CanEdit = false });

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Empty(pane.FindAll("#add-dependency"));
        Assert.Empty(pane.FindAll("#blocked-by-remove-7"));
        Assert.Empty(pane.FindAll("button#blocked-by-type-7"));
        Assert.Contains("Finish to start", pane.Find("#task-blocked-by").TextContent);
    }

    [Fact]
    public void A_reader_who_may_change_only_the_other_task_retypes_and_removes_that_link_but_adds_none_from_this_pane()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH, COLOUR with { CanChange = false }], [], 1)) with { CanEdit = false });

        IRenderedComponent<TaskPane> pane = ShowPane();

        Assert.Empty(pane.FindAll("#add-dependency"));
        Assert.NotEmpty(pane.FindAll("#blocked-by-remove-7"));
        Assert.NotEmpty(pane.FindAll("button#blocked-by-type-7"));
        Assert.Empty(pane.FindAll("#blocked-by-remove-9"));
    }

    [Fact]
    public void Retyping_and_removing_a_dependency_send_the_task_the_other_task_and_the_side()
    {
        UseLanguage("en");
        Answer(Detail(new TaskDependencies([SKETCH], [COLOUR], 1)));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Pick("blocked-by-type-7", 2);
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
    public void Adding_a_dependency_lists_the_other_tasks_and_adds_the_one_picked_on_the_side_picked()
    {
        UseLanguage("en");
        Answer(Detail(TaskDependencies.None));
        Server.Answer<IDependencyService, IReadOnlyList<SearchSuggestion>>(service => service.FindLinkableAsync(default!, default), [new SearchSuggestion(7, "Sketch the hero", "Release")]);
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#add-dependency").Click();
        pane.Find("#add-dependency-Blocking").Click();
        pane.WaitForElement("#add-dependency-option-0");
        Assert.Empty(pane.FindAll("#add-dependency-none"));
        LinkableQuery asked = Assert.Single(Server.Sent<IDependencyService, LinkableQuery>(service => service.FindLinkableAsync(default!, default)));
        Assert.Equal((1L, string.Empty), (asked.TaskId, asked.Text));
        pane.Find("#add-dependency-option-0").Click();

        pane.WaitForAssertion(() =>
        {
            DependencyForm sent = Assert.Single(Server.Sent<IDependencyService, DependencyForm>(service => service.SetDependencyAsync(default!, default)));
            Assert.Equal((1L, (long?)7, DependencyDirection.Blocking, DependencyType.FinishToStart), (sent.TaskId, sent.OtherTaskId, sent.Direction, sent.Type));
        });
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_dependency_that_shifts_tasks_holds_their_notices_and_offers_to_undo_the_shifts(string code)
    {
        DateChangeResult shifted = new() { UndoToken = Guid.NewGuid(), Shifted = [new ShiftedTask(1, "Ship feature", new DateMove(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 22)), default)] };

        UndoOffer offer = await AddDependencyAsync(code, shifted);

        Assert.Equal(shifted.UndoToken, offer.UndoToken);
        Assert.True(Assert.Single(Server.Sent<IDependencyService, DependencyForm>(service => service.SetDependencyAsync(default!, default))).IsNoticeHeld);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task A_dependency_that_only_meets_kept_tasks_still_lists_them(string code)
    {
        DateChangeResult kept = new() { Kept = [new KeptTask(1, "Ship feature", ShiftKeptReason.Closed)] };

        UndoOffer offer = await AddDependencyAsync(code, kept);

        Assert.Null(offer.UndoToken);
        Assert.Single(offer.Dates!.Kept);
    }

    [Fact]
    public async Task A_dependency_shows_before_the_server_answers_and_is_taken_back_with_the_reason_when_refused()
    {
        UseLanguage("en");
        Answer(Detail(TaskDependencies.None));
        Server.Answer<IDependencyService, IReadOnlyList<SearchSuggestion>>(service => service.FindLinkableAsync(default!, default), [new SearchSuggestion(7, "Sketch the hero", "Release")]);
        TaskCompletionSource<DateChangeResult> answer = Server.HoldNext<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default));
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#add-dependency").Click();
        Task adding = pane.WaitForElement("#add-dependency-option-0").ClickAsync();
        pane.WaitForAssertion(() => Assert.Contains("Sketch the hero", pane.Find("#task-blocked-by").TextContent));

        await pane.InvokeAsync(() => answer.SetException(new RefusedException(Refusal.DependencyCycle)));
        await adding;

        pane.WaitForAssertion(() => Assert.Empty(pane.FindAll("#task-blocked-by")));
        Assert.NotEmpty(pane.FindAll("#task-addable [role=alert]"));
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

        pane.Find("#task-status-line #start-task").Click();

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
            .Add(component => component.Entry, new ActivityView(new PersonSummary(1, "Omar", "omar@example.com").AsActor(), default, kind, nameof(DependencyType.FinishToStart), name, null)));

        Assert.Contains(words, System.Text.RegularExpressions.Regex.Replace(sentence.Markup, "<[^>]+>", string.Empty));
    }

    private void RecordOffer(object? sender, UndoOffer offer) => _offers.Add(offer);

    /// <summary>Adds a dependency on Sketch the hero in the pane, the server answering <paramref name="answer" />, and returns what the pane offered.</summary>
    private async Task<UndoOffer> AddDependencyAsync(string code, DateChangeResult answer)
    {
        UseLanguage(code);
        Answer(Detail(TaskDependencies.None));
        Server.Answer<IDependencyService, IReadOnlyList<SearchSuggestion>>(service => service.FindLinkableAsync(default!, default), [new SearchSuggestion(7, "Sketch the hero", "Release")]);
        Server.Answer<IDependencyService, DateChangeResult>(service => service.SetDependencyAsync(default!, default), answer);
        _offers.Clear();
        Services.GetRequiredService<IUndoOffers>().Offered += RecordOffer;
        IRenderedComponent<TaskPane> pane = ShowPane();

        pane.Find("#add-dependency").Click();
        await pane.WaitForElement("#add-dependency-option-0").ClickAsync();

        pane.WaitForAssertion(() => Assert.Single(_offers));
        Services.GetRequiredService<IUndoOffers>().Offered -= RecordOffer;
        return _offers[0];
    }

    private IRenderedComponent<TaskPane> ShowPane()
    {
        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(component => component.TaskId, 1)));
        pane.WaitForAssertion(() => Assert.NotEmpty(pane.FindAll("#task-dependencies-section, #add-dependency")));
        return pane;
    }

    private void Answer(TaskDetail detail)
    {
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default), detail);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default), new OrganisationSettings());
    }

    private static TaskDetail Detail(TaskDependencies dependencies) => DefaultServerAnswers.BARE_TASK_DETAIL with { Dependencies = dependencies };
}
