using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.Application.Tasks;
using Hasana.RemoteService;
using Hasana.Server.Client.Reading;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>When a call takes the answer asked for ahead of it, and when it asks for itself.</summary>
public sealed class EarlyAnswersTests
{
    private const long TASK = DefaultServerAnswers.SETUP_TASK;
    private const string EARLY = "Early";

    private static readonly string READ_TASK = RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.GetTaskAsync));

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeRemoteServer _server = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly EarlyAnswers _early;

    public EarlyAnswersTests()
    {
        _early = new EarlyAnswers(_server, _clock);
        DefaultServerAnswers.Configure(_server);
    }

    [Fact]
    public async Task An_early_answer_is_given_once()
    {
        Offer(TASK);

        Assert.Equal(EARLY, await ReadNameAsync(TASK));
        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, await ReadNameAsync(TASK));
    }

    [Fact]
    public async Task An_early_answer_is_not_given_to_a_call_about_something_else()
    {
        Offer(DefaultServerAnswers.SKELETON_TASK_DETAIL.Id);

        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, await ReadNameAsync(TASK));
    }

    [Fact]
    public async Task An_early_answer_is_no_longer_given_after_its_lifetime()
    {
        Offer(TASK);

        _clock.Advance(EarlyAnswers.LIFETIME + TimeSpan.FromSeconds(1));

        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, await ReadNameAsync(TASK));
    }

    [Fact]
    public async Task A_change_forgets_what_was_asked_for_before_it_and_while_it_ran()
    {
        TaskCompletionSource<object?> renaming = _server.Hold<ITaskService>(service => service.RenameTaskAsync(default!, default));
        Offer(TASK);
        Task change = _early.InvokeAsync(RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.RenameTaskAsync)), [RemoteJson.ToElement(new TaskRenameForm())], Ct);
        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, await ReadNameAsync(TASK));
        Offer(TASK);

        renaming.SetResult(null);
        await change;

        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, await ReadNameAsync(TASK));
    }

    [Fact]
    public async Task What_the_frame_of_a_page_reads_meanwhile_forgets_nothing()
    {
        Offer(TASK);

        await _early.InvokeAsync<bool>(RemoteRoutes.RouteOf(nameof(IFormService), nameof(IFormService.HasOfferedFormsAsync)), [], Ct);
        await _early.InvokeAsync<SearchNames>(RemoteRoutes.RouteOf(nameof(ISearchService), nameof(ISearchService.NameAsync)), [RemoteJson.ToElement(new SearchNameForm())], Ct);

        Assert.Equal(EARLY, await ReadNameAsync(TASK));
    }

    [Fact]
    public async Task A_change_is_under_way_until_the_server_answers_it_and_a_read_is_none()
    {
        TaskCompletionSource<object?> renaming = _server.Hold<ITaskService>(service => service.RenameTaskAsync(default!, default));
        await ReadNameAsync(TASK);
        Assert.True(_early.WhenChangedAsync().IsCompleted);

        Task change = _early.InvokeAsync(RemoteRoutes.RouteOf(nameof(ITaskService), nameof(ITaskService.RenameTaskAsync)), [RemoteJson.ToElement(new TaskRenameForm())], Ct);
        Task changed = _early.WhenChangedAsync();
        Assert.False(changed.IsCompleted);
        renaming.SetResult(null);
        await change;

        await changed;
        Assert.True(_early.WhenChangedAsync().IsCompleted);
    }

    [Fact]
    public async Task An_early_refusal_is_given_as_the_call_s_own()
    {
        _early.Start().Offer(ReadOf(TASK), () => Task.FromException<object?>(new RefusedException(Refusal.UnknownTask)));

        RefusedException refused = await Assert.ThrowsAsync<RefusedException>(() => ReadNameAsync(TASK));

        Assert.Equal(Refusal.UnknownTask, refused.Reason);
    }

    [Fact]
    public async Task What_was_asked_for_ahead_answers_one_call_once_it_is_offered()
    {
        AskedRead asked = _early.Ask<TaskDetail>(ReadOf(TASK));
        _early.Offer(asked);

        await ReadNameAsync(TASK);
        Assert.Single(_server.Routes);

        await ReadNameAsync(TASK);
        Assert.Equal(2, _server.Routes.Count);
    }

    [Fact]
    public async Task What_was_asked_for_before_answers_were_forgotten_is_not_offered()
    {
        AskedRead asked = _early.Ask<TaskDetail>(ReadOf(TASK));
        _early.Forget();
        _early.Offer(asked);

        await ReadNameAsync(TASK);

        Assert.Equal(2, _server.Routes.Count);
    }

    [Fact]
    public async Task What_was_asked_for_ahead_and_failed_is_asked_for_anew()
    {
        _server.HoldNext<ITaskService, TaskDetail>(service => service.GetTaskAsync(default, default)).SetException(new HttpRequestException());
        _early.Offer(_early.Ask<TaskDetail>(ReadOf(TASK)));

        Assert.Equal(DefaultServerAnswers.SETUP_TASK_DETAIL.Name, await ReadNameAsync(TASK));
    }

    private static EarlyRead ReadOf(long taskId) => new(READ_TASK, RemoteJson.ToElement(taskId));

    private void Offer(long taskId) =>
        _early.Start().Offer(ReadOf(taskId), () => Task.FromResult<object?>(DefaultServerAnswers.SETUP_TASK_DETAIL with { Name = EARLY }));

    private async Task<string> ReadNameAsync(long taskId)
    {
        JsonElement[] arguments = [RemoteJson.ToElement(taskId)];
        return (await _early.InvokeAsync<TaskDetail>(READ_TASK, arguments, Ct)).Name;
    }
}
