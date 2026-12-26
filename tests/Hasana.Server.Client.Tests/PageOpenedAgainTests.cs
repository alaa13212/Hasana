using System.Text.Json;
using Bunit;
using Hasana.Application.MyWork;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.RemoteService;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Reading;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a page opened for the second time shows while Hasana has not answered yet.</summary>
public sealed class PageOpenedAgainTests : LocalisedContextBase
{
    private const string TASK = "#my-task-11 .task-name";

    public PageOpenedAgainTests()
    {
        Services.AddScoped<IRemoteServiceInvoker>(_ => new RecentAnswers(new TextSending(Server), TimeProvider.System));
        Server.Answer<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default), new PageDefault(null, true));
        Server.Answer<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default), Mine("Rig the cape"));
    }

    [Fact]
    public void My_Tasks_shows_the_tasks_read_before_and_then_the_ones_Hasana_answers()
    {
        AssertShows(Render<MyTasksPage>(), "Rig the cape");
        Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        TaskCompletionSource<MyTasks> tasks = Server.Hold<IMyWorkService, MyTasks>(service => service.GetMyTasksAsync(default!, default));

        IRenderedComponent<MyTasksPage> again = Render<MyTasksPage>();
        AssertShows(again, "Rig the cape");
        tasks.SetResult(Mine("Rig the new cape"));

        AssertShows(again, "Rig the new cape");
    }

    [Fact]
    public void A_default_changed_meanwhile_leaves_the_view_that_is_shown()
    {
        AssertShows(Render<MyTasksPage>(), "Rig the cape");
        TaskCompletionSource<PageDefault> read = Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        IRenderedComponent<MyTasksPage> again = Render<MyTasksPage>();
        AssertShows(again, "Rig the cape");
        int renderCount = again.RenderCount;

        read.SetResult(new PageDefault(new SavedViewSummary(1, "Default", true, new SavedViewSettings { Layout = ViewLayout.Calendar }), true));

        again.WaitForState(() => again.RenderCount > renderCount);
        AssertShows(again, "Rig the cape");
    }

    private static MyTasks Mine(string name) => new([MyTaskLists.Group(new MyTaskRow(new TaskRow(11, name, WorkStatus.ToDo, 0), null, true))]);

    private static void AssertShows(IRenderedComponent<MyTasksPage> page, string name) =>
        page.WaitForAssertion(() => Assert.Equal(name, page.Find(TASK).TextContent.Trim()));

    /// <summary>Answers as <paramref name="server" /> does, with the text Hasana would send.</summary>
    private sealed class TextSending(IRemoteServiceInvoker server) : IRemoteServiceInvoker
    {
        public Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) => server.InvokeAsync<TResult>(route, arguments, cancellationToken);

        public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
        {
            object? answer = await server.InvokeAsync<object?>(route, arguments, cancellationToken);
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(answer, RemoteJson.OPTIONS);
            return new RemoteAnswer<TResult>(JsonSerializer.Deserialize<TResult>(json, RemoteJson.OPTIONS)!, json);
        }

        public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) => server.InvokeAsync(route, arguments, cancellationToken);
    }
}
