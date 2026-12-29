using Bunit;
using Hasana.Application.People;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class AssigneePickerLoadScreenTests : LocalisedContextBase
{
    private static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(5);

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 8, 9, 0, 0, TimeSpan.Zero));

    public AssigneePickerLoadScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
    }

    [Theory]
    [InlineData("en", "Full", "2 of 6 open tasks", "9 of 6 open tasks, full")]
    [InlineData("ar", "ممتلئ", "المهام المفتوحة: 2 من 6", "المهام المفتوحة: 9 من 6، ممتلئ")]
    public void Task_pane_picker_opens_at_once_then_fills_counts_and_marks_full_members_and_hides_unseen_ones(
        string code, string fullWord, string underSr, string fullSr)
    {
        UseLanguage(code);
        PersonSummary huda = new(7, "Huda Karim", "huda@alnoor.example");
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        PersonSummary external = new(9, "Nadia Mansour", "nadia@alnoor.example");
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [huda, mona]);
        Server.Answer<ITaskService, IReadOnlyList<TeamChoice>>(service => service.GetDestinationsAsync(0, default), [new TeamChoice(5, "Marketing", [external])]);
        TaskCompletionSource<AssigneeLoads> pending = Server.Hold<ITaskService, AssigneeLoads>(service => service.GetAssigneeLoadsAsync(0, default));

        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK)));
        Assert.Empty(Server.CallsTo<ITaskService>(service => service.GetAssigneeLoadsAsync(0, default)));

        pane.Find("#task-assignee").Click();

        Assert.Single(pane.FindAll("#task-assignee-options"));
        Assert.Empty(pane.FindAll("#task-assignee-options .assignee-load"));
        Assert.Single(Server.CallsTo<ITaskService>(service => service.GetAssigneeLoadsAsync(0, default)));

        pending.SetResult(new AssigneeLoads(6, new Dictionary<long, int> { [huda.Id] = 2, [mona.Id] = 9 }));
        pane.WaitForState(() => pane.FindAll("#task-assignee-options .assignee-load").Count == 2);

        AngleSharp.Dom.IElement hudaOption = pane.Find("#task-assignee-option-1");
        AngleSharp.Dom.IElement monaOption = pane.Find("#task-assignee-option-2");
        AngleSharp.Dom.IElement externalOption = pane.Find("#task-assignee-option-3");

        AngleSharp.Dom.IElement hudaBadge = hudaOption.QuerySelector(".assignee-load")!;
        Assert.False(hudaBadge.ClassList.Contains("is-full"));
        Assert.Contains("2/6", hudaBadge.TextContent);
        Assert.Null(hudaBadge.QuerySelector(".assignee-load-full"));
        Assert.Equal(underSr, hudaBadge.QuerySelector(".sr-only")!.TextContent.Trim());

        AngleSharp.Dom.IElement monaBadge = monaOption.QuerySelector(".assignee-load")!;
        Assert.True(monaBadge.ClassList.Contains("is-full"));
        Assert.Contains("9/6", monaBadge.TextContent);
        Assert.Equal(fullWord, monaBadge.QuerySelector(".assignee-load-full")!.TextContent.Trim());
        Assert.Equal(fullSr, monaBadge.QuerySelector(".sr-only")!.TextContent.Trim());

        Assert.Null(externalOption.QuerySelector(".assignee-load"));
        AssertFitsAPhone(pane);
    }

    [Theory]
    [InlineData("en", "Full", "0 of 6 open tasks", "6 of 6 open tasks, full")]
    [InlineData("ar", "ممتلئ", "المهام المفتوحة: 0 من 6", "المهام المفتوحة: 6 من 6، ممتلئ")]
    public async Task Accept_dialog_picker_opens_at_once_fills_counts_and_submits_picked_assignee(
        string code, string fullWord, string zeroSr, string fullSr)
    {
        UseLanguage(code);
        PersonSummary huda = new(7, "Huda Karim", "huda@alnoor.example");
        PersonSummary mona = new(8, "Mona Al-Saud", "mona@alnoor.example");
        Server.Answer<ITaskService, TaskDetail>(service => service.GetTaskAsync(0, default),
            DefaultServerAnswers.SETUP_TASK_DETAIL with { RequestedDate = new DateOnly(2026, 12, 20), Triage = new TriageRights(CanTriage: true, CanClaim: false) });
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [huda, mona]);
        TaskCompletionSource<AssigneeLoads> pending = Server.Hold<ITaskService, AssigneeLoads>(service => service.GetAssigneeLoadsAsync(0, default));

        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK)));

        pane.Find("#accept-assignee").Click();

        Assert.Single(pane.FindAll("#accept-assignee-options"));
        Assert.Empty(pane.FindAll("#accept-assignee-options .assignee-load"));

        pending.SetResult(new AssigneeLoads(6, new Dictionary<long, int> { [huda.Id] = 0, [mona.Id] = 6 }));
        pane.WaitForState(() => pane.FindAll("#accept-assignee-options .assignee-load").Count == 2);

        AngleSharp.Dom.IElement hudaBadge = pane.Find("#accept-assignee-option-0 .assignee-load");
        Assert.False(hudaBadge.ClassList.Contains("is-full"));
        Assert.Contains("0/6", hudaBadge.TextContent);
        Assert.Equal(zeroSr, hudaBadge.QuerySelector(".sr-only")!.TextContent.Trim());

        AngleSharp.Dom.IElement monaBadge = pane.Find("#accept-assignee-option-1 .assignee-load");
        Assert.True(monaBadge.ClassList.Contains("is-full"));
        Assert.Contains("6/6", monaBadge.TextContent);
        Assert.Equal(fullWord, monaBadge.QuerySelector(".assignee-load-full")!.TextContent.Trim());
        Assert.Equal(fullSr, monaBadge.QuerySelector(".sr-only")!.TextContent.Trim());

        await pane.Find("#accept-assignee-option-1").ClickAsync();
        await pane.Find("#accept-task-form").SubmitAsync();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal(mona.Id, sent.PersonId);
        AssertFitsAPhone(pane);
    }

    [Fact]
    public void Failing_load_read_leaves_the_picker_usable_without_refusal()
    {
        UseLanguage("en");
        Server.Fault<ITaskService, AssigneeLoads>(service => service.GetAssigneeLoadsAsync(0, default), new InvalidOperationException("offline"));

        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK)));
        pane.Pick("task-assignee", 1);

        Assert.Empty(pane.FindAll("#task-pane [role=alert]"));
        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal(7L, sent.PersonId);
    }

    [Fact]
    public async Task Hanging_load_read_times_out_and_leaves_the_picker_usable()
    {
        UseLanguage("en");
        PersonSummary huda = new(7, "Huda Karim", "huda@alnoor.example");
        Server.Answer<ITaskService, IReadOnlyList<PersonSummary>>(service => service.GetAssignableAsync(0, default), [huda]);
        TaskCompletionSource<AssigneeLoads> held = Server.Hold<ITaskService, AssigneeLoads>(service => service.GetAssigneeLoadsAsync(0, default));

        IRenderedComponent<TaskPane> pane = WaitUntilEditable(Render<TaskPane>(parameters => parameters.Add(shown => shown.TaskId, DefaultServerAnswers.SETUP_TASK)));
        pane.Find("#task-assignee").Click();

        Assert.Single(pane.FindAll("#task-assignee-options"));
        Assert.Single(Server.CallsTo<ITaskService>(service => service.GetAssigneeLoadsAsync(0, default)));

        int renders = pane.RenderCount;
        _clock.Advance(READ_LIMIT);
        pane.WaitForState(() => pane.RenderCount > renders);
        held.SetResult(new AssigneeLoads(6, new Dictionary<long, int> { [huda.Id] = 2 }));

        Assert.Empty(pane.FindAll("#task-assignee-options .assignee-load"));
        Assert.Empty(pane.FindAll("#task-pane [role=alert]"));

        await pane.Find("#task-assignee-option-1").ClickAsync();

        AssignTaskForm sent = Assert.Single(Server.Sent<ITaskService, AssignTaskForm>(service => service.AssignTaskAsync(default!, default)));
        Assert.Equal(huda.Id, sent.PersonId);
    }
}
