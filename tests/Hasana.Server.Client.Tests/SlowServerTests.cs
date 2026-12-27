using System.Net;
using System.Text.Json;
using Bunit;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Tests.DependencyInjection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What a page shows while Hasana takes long to answer or never does.</summary>
public sealed class SlowServerTests : BunitContext
{
    private const string STORED = "TaskService/GetTask";
    private const string NEVER_STORED = "TaskService/GetAssignable";

    private static readonly TimeSpan SLOW = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);
    private readonly Connection _connection;
    private readonly DeviceCopies _copies;
    private readonly SlowServer _server;
    private int _lossCount;

    public SlowServerTests()
    {
        _connection = new Connection(_clock);
        _copies = new DeviceCopies(new StubBrowserCopies(), _clock);
        _server = new SlowServer(_clock) { Delay = SLOW };
        _connection.Changed += CountLoss;
        Services.AddActing();
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<IConnection>(_connection);
        Services.AddSingleton<TimeProvider>(_clock);
        Services.AddSingleton<IRemoteServiceInvoker>(new CopiedReads(_server, _connection, _copies, _clock));
    }

    [Theory]
    [InlineData(true, 10)]
    [InlineData(false, 2)]
    public async Task A_server_that_always_takes_long_is_asked_once_and_its_late_answer_replaces_the_copy(bool isAnsweredBefore, int patience)
    {
        if (isAnsweredBefore)
            _connection.Answer();

        IRenderedComponent<Page> page = await OpenAsync(STORED);
        await PassAsync(page, TimeSpan.FromSeconds(patience) - SECOND);
        Assert.Empty(page.Instance.Shown);
        await PassAsync(page, SECOND);
        page.WaitForAssertion(() => Assert.Equal(("copy", DefaultServerAnswers.POSTED), (page.Instance.Shown, page.Instance.CopiedNow)));

        await PassAsync(page, SLOW - TimeSpan.FromSeconds(patience));

        page.WaitForAssertion(() => Assert.Equal(("answer 1", null), (page.Instance.Shown, page.Instance.CopiedNow)));
        await PassAsync(page, TimeSpan.FromMinutes(2));
        Assert.Equal((1, 0), (_server.Calls.Count, _lossCount));
    }

    [Fact]
    public async Task What_was_answered_beside_a_late_answer_is_not_asked_again()
    {
        IRenderedComponent<Page> page = await OpenAsync(STORED, NEVER_STORED);

        await PassAsync(page, TimeSpan.FromMinutes(2));

        page.WaitForAssertion(() => Assert.Equal(("answer 1, answer 2", null), (page.Instance.Shown, page.Instance.CopiedNow)));
        Assert.Equal((2, 0), (_server.Calls.Count, _lossCount));
    }

    [Fact]
    public async Task What_is_refused_late_is_no_copy_any_more()
    {
        _server.Refusal = Refusal.UnknownTask;
        IRenderedComponent<Page> page = await OpenAsync(STORED);

        await PassAsync(page, SLOW);

        page.WaitForAssertion(() => Assert.Equal((Refusal.UnknownTask, null), (page.Instance.RefusedNow, page.Instance.CopiedNow)));
        Assert.Single(_server.Calls);
        Assert.Null(await _copies.FindAsync(StoredRead.Find(STORED, Page.ARGUMENTS)!));
    }

    [Fact]
    public async Task A_change_made_while_an_answer_is_late_is_read_anew()
    {
        IRenderedComponent<Page> page = await OpenAsync(STORED);
        await PassAsync(page, CopiedReads.PATIENCE);
        page.WaitForAssertion(() => Assert.Equal("copy", page.Instance.Shown));

        await page.InvokeAsync(page.Instance.ChangeAsync);
        await PassAsync(page, TimeSpan.FromMinutes(1));

        page.WaitForAssertion(() => Assert.Equal("answer 2", page.Instance.Shown));
    }

    [Fact]
    public async Task An_answer_from_before_a_change_does_not_show_after_it()
    {
        IRenderedComponent<Page> page = await OpenAsync(STORED);
        await PassAsync(page, TimeSpan.FromSeconds(5));
        TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task change = page.InvokeAsync(() => page.Instance.ChangeAndReadAsync(changed.Task));
        await PassAsync(page, TimeSpan.FromSeconds(10));
        Assert.Single(_server.Calls);

        changed.SetResult();
        await PassAsync(page, TimeSpan.FromMinutes(1));

        page.WaitForAssertion(() => Assert.Equal(("answer 2", null), (page.Instance.Shown, page.Instance.CopiedNow)));
        await change;
    }

    [Fact]
    public async Task A_late_answer_that_fails_is_asked_for_anew()
    {
        _server.FailureCount = 1;
        IRenderedComponent<Page> page = await OpenAsync(STORED);

        await PassAsync(page, TimeSpan.FromMinutes(1));

        page.WaitForAssertion(() => Assert.Equal(("answer 2", null), (page.Instance.Shown, page.Instance.CopiedNow)));
    }

    [Fact]
    public async Task A_server_that_always_fails_late_is_asked_only_once_more()
    {
        _server.FailureCount = int.MaxValue;
        IRenderedComponent<Page> page = await OpenAsync(STORED);

        await PassAsync(page, TimeSpan.FromMinutes(2));

        Assert.Equal(("copy", DefaultServerAnswers.POSTED), (page.Instance.Shown, page.Instance.CopiedNow));
        Assert.Equal(2, _server.Calls.Count);
    }

    [Fact]
    public async Task A_page_without_a_copy_waits_for_the_connection_once_nothing_was_answered_for_long()
    {
        _server.Delay = Timeout.InfiniteTimeSpan;
        await _copies.BelongToAsync(1);
        IRenderedComponent<Page> page = Render<Page>(parameters => parameters.Add(opened => opened.Routes, [STORED]));

        await PassAsync(page, CopiedReads.LOST_AFTER);

        page.WaitForAssertion(() => Assert.True(_connection.IsOffline));
        _server.Delay = TimeSpan.Zero;
        await page.InvokeAsync(_connection.Answer);
        page.WaitForAssertion(() => Assert.Equal(("answer 2", null), (page.Instance.Shown, page.Instance.CopiedNow)));
    }

    [Fact]
    public async Task A_server_that_never_answers_counts_as_no_connection_and_what_it_says_once_back_replaces_the_copy()
    {
        _server.Delay = Timeout.InfiniteTimeSpan;
        IRenderedComponent<Page> page = await OpenAsync(STORED);
        await PassAsync(page, CopiedReads.PATIENCE);
        page.WaitForAssertion(() => Assert.Equal("copy", page.Instance.Shown));
        Assert.False(_connection.IsOffline);

        await PassAsync(page, TimeSpan.FromSeconds(20));

        page.WaitForAssertion(() => Assert.True(_connection.IsOffline));
        _server.Delay = TimeSpan.Zero;
        await page.InvokeAsync(_connection.Answer);
        page.WaitForAssertion(() => Assert.Equal(("answer 2", null), (page.Instance.Shown, page.Instance.CopiedNow)));
    }

    [Fact]
    public async Task One_answer_that_never_comes_is_no_lost_connection_while_others_do()
    {
        _server.Delay = Timeout.InfiniteTimeSpan;
        IRenderedComponent<Page> page = await OpenAsync(STORED);
        await PassAsync(page, CopiedReads.PATIENCE);
        _connection.Answer();

        await PassAsync(page, TimeSpan.FromMinutes(1));

        Assert.Equal(0, _lossCount);
    }

    protected override void Dispose(bool disposing)
    {
        _connection.Changed -= CountLoss;
        base.Dispose(disposing);
    }

    private void CountLoss(object? sender, EventArgs args) => _lossCount += _connection.IsOffline ? 1 : 0;

    /// <summary>Opens a page that reads <paramref name="routes" />, one after the other, on a device that stores a copy of the first.</summary>
    private async Task<IRenderedComponent<Page>> OpenAsync(params string[] routes)
    {
        await _copies.BelongToAsync(1);
        await _copies.KeepAsync(StoredRead.Find(routes[0], Page.ARGUMENTS)!, new StoredAnswer(JsonSerializer.SerializeToUtf8Bytes("copy")));
        return Render<Page>(parameters => parameters.Add(page => page.Routes, routes));
    }

    /// <summary>Lets <paramref name="time" /> pass second by second, each with what it brings about.</summary>
    private async Task PassAsync(IRenderedComponent<Page> page, TimeSpan time)
    {
        for (TimeSpan passed = TimeSpan.Zero; passed < time; passed += SECOND)
        {
            _clock.Advance(SECOND);
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, Xunit.TestContext.Current.CancellationToken);
            await page.InvokeAsync(() => { });
        }
    }

    /// <summary>A page that shows what it reads.</summary>
    private sealed class Page : ActingComponentBase
    {
        public static readonly JsonElement[] ARGUMENTS = [RemoteJson.ToElement(12L)];

        [Parameter]
        public IReadOnlyList<string> Routes { get; set; } = [];

        public string Shown { get; private set; } = string.Empty;

        public DateTimeOffset? CopiedNow => CopiedAt;

        public Refusal? RefusedNow => Refusal;

        [Inject]
        private IRemoteServiceInvoker Server { get; set; } = null!;

        /// <summary>Makes a change that the page does not read again for.</summary>
        public Task ChangeAsync() => ActAsync(() => Task.CompletedTask, false);

        /// <summary>Makes <paramref name="change" /> and reads again after it.</summary>
        public Task ChangeAndReadAsync(Task change) => ActAsync(() => change);

        protected override Task OnInitializedAsync() => LoadAsync();

        protected override async Task ReadAsync(CancellationToken cancellationToken)
        {
            List<string> answers = [];
            foreach (string route in Routes)
                answers.Add(await Server.InvokeAsync<string>(route, ARGUMENTS, cancellationToken));

            Shown = string.Join(", ", answers);
        }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Shown);
    }

    /// <summary>Answers every call after <see cref="Delay" />, numbering the answers.</summary>
    private sealed class SlowServer(TimeProvider clock) : IRemoteServiceInvoker
    {
        public List<string> Calls { get; } = [];

        public TimeSpan Delay { get; set; }

        public Refusal? Refusal { get; set; }

        /// <summary>How many calls fail from now on.</summary>
        public int FailureCount { get; set; }

        public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) => InvokeAsync<string>(route, arguments, cancellationToken);

        public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
        {
            Calls.Add(route);
            string answer = $"answer {Calls.Count}";
            await Task.Delay(Delay, clock, cancellationToken);
            if (FailureCount-- > 0)
                throw new RemoteServiceException("failed", (int)HttpStatusCode.InternalServerError);

            return Refusal is { } reason ? throw new RefusedException(reason) : (TResult)(object)answer;
        }
    }
}
