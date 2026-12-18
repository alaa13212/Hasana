using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.SignIn;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class MyTasksPageTests : LocalisedContextBase
{
    private const long ME = 1;

    private static readonly DateOnly DUE = new(2026, 12, 10);

    private static readonly MyTasks MINE = new(
        [
            new MyTaskRow(new TaskRow(11, "Rig the cape", WorkStatus.ToDo, 0), null, true, true),
            new MyTaskRow(new TaskRow(12, "Judge the walk", WorkStatus.InProgress, 0), null, false, false, OwedKind.Review, DUE),
            new MyTaskRow(new TaskRow(13, "Pick a palette", WorkStatus.ToDo, 0), null, true),
        ],
        [new MyTaskRow(new TaskRow(21, "Wait for sound", WorkStatus.InProgress, 0), null, true)],
        [new MyTaskRow(new TaskRow(31, "Block the shot", WorkStatus.Done, 0), null, true)]);

    private readonly StubBrowserDragging _dragging = new();

    public MyTasksPageTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(_dragging);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), MINE);
    }

    [Theory]
    [InlineData("en", "My tasks", "Your move", "Waiting on others (1)", "Completed this week", "Back to you")]
    [InlineData("ar", "مهامي", "دورك", "بانتظار الآخرين (1)", "المكتمل هذا الأسبوع", "عادت إليك")]
    public void My_tasks_groups_by_who_must_act_with_waiting_folded(string code, string title, string yourMove, string waiting, string completed, string back)
    {
        UseLanguage(code);

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(title, page.Find("h1").TextContent.Trim());
        Assert.Equal(yourMove, page.Find("#your-move h2").TextContent.Trim());
        Assert.Equal(waiting, page.Find("#waiting-on-others summary").TextContent.Trim());
        Assert.False(page.Find("#waiting-on-others").HasAttribute("open"));
        Assert.Equal(completed, page.Find("#completed-this-week h2").TextContent.Trim());
        Assert.Equal(["my-task-11", "my-task-12", "my-task-13"], page.FindAll("#your-move-tasks > li").Select(item => item.Id));
        Assert.Equal(["my-task-21"], page.FindAll("#waiting-tasks > li").Select(item => item.Id));
        Assert.Equal(["my-task-31"], page.FindAll("#completed-tasks > li").Select(item => item.Id));
        Assert.Equal(back, page.Find("#my-task-11 .back-mark").TextContent);
        Assert.Single(page.FindAll(".back-mark"));
        Assert.Single(page.FindAll("#my-task-12 .owed-mark"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Empty_groups_say_so(string code)
    {
        UseLanguage(code);
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([], [], []));

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.Equal(3, page.FindAll("p.text-muted").Count);
        Assert.False(_dragging.IsDragging);
    }

    [Fact]
    public async Task Dragging_a_task_sends_the_task_it_now_goes_before()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(13, null, 1)));
        await page.InvokeAsync(() => _dragging.DropAsync(new ItemDrop(11, null, 3)));

        Assert.Equal([(13L, (long?)11), (11L, null)],
            Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)).Select(form => (form.TaskId, form.BeforeTaskId)));
    }

    [Fact]
    public void The_arrow_keys_move_a_task_one_place()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();

        page.Find("#my-task-handle-13").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });
        page.Find("#my-task-handle-11").KeyDown(new KeyboardEventArgs { Key = "ArrowUp" });

        MoveMyTaskForm sent = Assert.Single(Server.Sent<IMyWorkService, MoveMyTaskForm>(service => service.MoveAsync(default!, default)));
        Assert.Equal((13L, 12L), (sent.TaskId, sent.BeforeTaskId));
    }

    [Fact]
    public void A_task_the_person_only_answers_for_cannot_be_completed_here()
    {
        UseLanguage("en");

        IRenderedComponent<MyTasksPage> page = Show();

        Assert.False(page.Find("#my-task-11 button").HasAttribute("disabled"));
        Assert.Empty(page.FindAll("#my-task-12 button:not([disabled]):not([data-drag-handle])"));
    }

    [Fact]
    public async Task A_live_My_Tasks_change_reads_my_tasks_again()
    {
        UseLanguage("en");
        IRenderedComponent<MyTasksPage> page = Show();
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), new MyTasks([], [], []));

        await page.InvokeAsync(() => ((StubChangeFeed)Services.GetRequiredService<IChangeFeed>()).RaiseAsync(new LiveItem(LiveItemKind.MyWork, ME)));

        page.WaitForAssertion(() => Assert.Empty(page.FindAll("#your-move-tasks > li")));
    }

    private IRenderedComponent<MyTasksPage> Show()
    {
        RenderFragment content = builder =>
        {
            builder.OpenComponent<MyTasksPage>(0);
            builder.CloseComponent();
        };

        return Render<CascadingValue<SignedInPerson>>(parameters => parameters
            .Add(value => value.Value, new SignedInPerson(ME, "Huda", false))
            .Add(value => value.ChildContent, content)).FindComponent<MyTasksPage>();
    }
}
