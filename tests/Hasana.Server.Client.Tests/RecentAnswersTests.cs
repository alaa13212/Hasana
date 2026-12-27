using System.Text.Json;
using Bunit;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Refusals;
using Hasana.RemoteService;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Reading;
using Hasana.Server.Client.Tests.DependencyInjection;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>What a screen opened again shows before Hasana answers it.</summary>
public sealed class RecentAnswersTests : BunitContext
{
    private const string READ = "TaskService/GetAssignable";
    private const string LIST = "TagService/GetTags";
    private const string CHANGE = "TaskService/SetStatus";
    private const string OLD = "old";
    private const string NEW = "new";

    private static readonly JsonElement[] ARGUMENTS = [RemoteJson.ToElement(11L)];

    private readonly TextServer _server = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly StubChangeFeed _feed = new();
    private readonly Connection _connection;
    private readonly DeviceCopies _copies;
    private readonly RecentAnswers _recent;

    public RecentAnswersTests()
    {
        _connection = new Connection(_clock);
        _copies = new DeviceCopies(new StubBrowserCopies(), _clock);
        _recent = new RecentAnswers(new CopiedReads(_server, _connection, _copies, _clock), _clock);
        Services.AddActing();
        Services.AddSingleton<IRemoteServiceInvoker>(_recent);
        _feed.Heard += _recent.OutdateAtChange;
        Services.AddSingleton<IChangeFeed>(_feed);
        Services.AddSingleton<IConnection>(_connection);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Fact]
    public void A_screen_opened_again_shows_what_was_read_before_Hasana_answers()
    {
        Visit(OLD);

        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> again = Open();
        again.WaitForAssertion(() => Assert.Equal(OLD, again.Markup));

        answer.SetResult(NEW);

        again.WaitForAssertion(() => Assert.Equal(NEW, again.Markup));
        Assert.Equal(2, _server.ReadCount);
    }

    [Fact]
    public async Task The_same_answer_again_draws_nothing_anew()
    {
        Visit(OLD);

        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> again = Open();
        again.WaitForState(() => _server.ReadCount == 2);
        int renderCount = again.RenderCount;
        answer.SetResult(OLD);
        await again.InvokeAsync(async () => await Task.Yield());

        Assert.Equal(OLD, again.Markup);
        Assert.Equal(renderCount, again.RenderCount);
    }

    [Fact]
    public async Task A_change_made_here_has_the_next_screen_wait_for_Hasana()
    {
        Visit(OLD);
        await _recent.InvokeAsync(CHANGE, [], CancellationToken.None);

        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> again = Open();
        Assert.Empty(again.Markup);

        answer.SetResult(NEW);
        again.WaitForAssertion(() => Assert.Equal(NEW, again.Markup));
    }

    [Fact]
    public async Task A_read_that_a_change_overtook_is_not_shown_again()
    {
        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> first = Open();
        await _recent.InvokeAsync(CHANGE, [], CancellationToken.None);
        answer.SetResult(OLD);
        first.WaitForAssertion(() => Assert.Equal(OLD, first.Markup));

        _server.Hold();

        Assert.Empty(Open().Markup);
    }

    [Fact]
    public void What_was_read_long_ago_is_not_shown()
    {
        Visit(OLD);
        _clock.Advance(RecentAnswers.LIFETIME + TimeSpan.FromSeconds(1));

        _server.Hold();

        Assert.Empty(Open().Markup);
    }

    [Fact]
    public void What_the_person_may_no_longer_read_goes_once_Hasana_says_so()
    {
        Visit(OLD);

        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> again = Open();
        answer.SetException(new RefusedException(Refusal.UnknownProject));

        again.WaitForAssertion(() => Assert.Equal(nameof(Refusal.UnknownProject), again.Markup));
    }

    [Fact]
    public async Task Reading_again_on_the_same_screen_always_waits_for_Hasana()
    {
        IRenderedComponent<Screen> shown = Visit(OLD);

        _server.Text = NEW;
        await shown.InvokeAsync(shown.Instance.RefreshAsync);

        Assert.Equal(NEW, shown.Markup);
        Assert.Equal(2, _server.ReadCount);
    }

    [Fact]
    public void A_screen_that_does_not_ask_for_it_waits_for_Hasana()
    {
        Visit(OLD);

        _server.Hold();

        Assert.Empty(Open(shouldShowRecent: false).Markup);
    }

    [Fact]
    public async Task After_a_live_update_what_was_read_before_shows_only_until_Hasana_answers()
    {
        Visit(OLD);
        await _feed.RaiseAsync(new LiveItem(LiveItemKind.Task, 11));

        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> again = Open();
        Assert.Equal(OLD, again.Markup);

        answer.SetResult(NEW);
        again.WaitForAssertion(() => Assert.Equal(NEW, again.Markup));
    }

    [Fact]
    public async Task A_screen_opened_again_is_noted_as_a_copy_as_soon_as_Hasana_takes_too_long_and_no_later()
    {
        await _copies.BelongToAsync(DefaultServerAnswers.ADMIN.Id);
        Visit(OLD);
        TaskCompletionSource<string> answer = _server.Hold();
        IRenderedComponent<Screen> again = Open();
        again.WaitForState(() => _server.ReadCount == 2);
        _clock.Advance(CopiedReads.PATIENCE - TimeSpan.FromSeconds(1));
        Assert.Equal(OLD, again.Markup);

        _clock.Advance(TimeSpan.FromSeconds(1));
        again.WaitForAssertion(() => Assert.Equal($"{OLD} (copy)", again.Markup));

        answer.SetResult(NEW);
        again.WaitForAssertion(() => Assert.Equal(NEW, again.Markup));
    }

    [Fact]
    public async Task What_a_screen_does_to_its_answer_does_not_show_on_the_next_one()
    {
        List<string> first = await ReadListAsync();
        List<string> second = await ReadListAsync();
        second.Clear();
        first.Clear();

        Assert.Equal([OLD], await ReadListAsync());
        Assert.Equal(1, _server.ReadCount);
    }

    [Fact]
    public async Task What_was_read_ahead_lately_shows_at_once_without_asking_again()
    {
        _server.Text = OLD;
        await ReadAheadAsync();
        _clock.Advance(TimeSpan.FromSeconds(5));
        _server.Hold();

        Assert.Equal(OLD, Open().Markup);
        Assert.Equal(1, _server.ReadCount);
    }

    [Fact]
    public async Task What_was_read_ahead_longer_ago_shows_at_once_until_Hasana_answers()
    {
        _server.Text = OLD;
        await ReadAheadAsync();
        _clock.Advance(TimeSpan.FromSeconds(30));
        TaskCompletionSource<string> answer = _server.Hold();

        IRenderedComponent<Screen> opened = Open();
        Assert.Equal(OLD, opened.Markup);

        answer.SetResult(NEW);
        opened.WaitForAssertion(() => Assert.Equal(NEW, opened.Markup));
    }

    [Fact]
    public async Task A_screen_opened_while_it_is_read_ahead_takes_that_answer()
    {
        TaskCompletionSource<string> answer = _server.Hold();
        Task ahead = ReadAheadAsync();
        IRenderedComponent<Screen> opened = Open();
        Assert.Empty(opened.Markup);

        answer.SetResult(NEW);
        await ahead;

        opened.WaitForAssertion(() => Assert.Equal(NEW, opened.Markup));
        Assert.Equal(1, _server.ReadCount);
    }

    [Fact]
    public async Task A_screen_asks_for_itself_when_reading_ahead_failed_or_was_overtaken_by_a_change()
    {
        TaskCompletionSource<string> answer = _server.Hold();
        Task ahead = ReadAheadAsync();
        IRenderedComponent<Screen> opened = Open();
        _server.Release(NEW);
        answer.SetException(new RemoteServiceException("Down", 500));
        await Assert.ThrowsAsync<RemoteServiceException>(() => ahead);
        opened.WaitForAssertion(() => Assert.Equal(NEW, opened.Markup));

        await _recent.InvokeAsync(CHANGE, [], CancellationToken.None);
        TaskCompletionSource<string> overtaken = _server.Hold();
        ahead = ReadAheadAsync();
        await _recent.InvokeAsync(CHANGE, [], CancellationToken.None);
        _server.Release(NEW);

        Assert.Equal(NEW, Open().Markup);
        overtaken.SetResult(OLD);
        await ahead;
    }

    [Fact]
    public async Task What_is_kept_is_not_read_ahead()
    {
        Visit(OLD);

        await ReadAheadAsync();

        Assert.Equal(1, _server.ReadCount);
    }

    private Task<string> ReadAheadAsync() =>
        new RecentReading(_clock.GetTimestamp()) { IsAhead = true }.RunAsync(() => _recent.InvokeAsync<string>(READ, ARGUMENTS, CancellationToken.None), _ => { });

    /// <summary>Reads a list as a screen that takes what was read before.</summary>
    private Task<List<string>> ReadListAsync()
    {
        _server.Text = OLD;
        return new RecentReading(0) { CanShowOlder = true }.RunAsync(() => _recent.InvokeAsync<List<string>>(LIST, [], CancellationToken.None), _ => { });
    }

    private IRenderedComponent<Screen> Visit(string text)
    {
        _server.Text = text;
        IRenderedComponent<Screen> screen = Open();
        Assert.Equal(text, screen.Markup);
        _clock.Advance(TimeSpan.FromSeconds(1));
        return screen;
    }

    private IRenderedComponent<Screen> Open(bool shouldShowRecent = true) => Render<Screen>(parameters => parameters.Add(screen => screen.IsRecentShown, shouldShowRecent));

    private sealed class Screen : ActingComponentBase
    {
        private string? _text;

        [Parameter]
        public bool IsRecentShown { get; set; }

        [Inject]
        private IRemoteServiceInvoker Server { get; set; } = null!;

        protected override bool ShouldShowRecent => IsRecentShown;

        public Task RefreshAsync() => ReloadAsync();

        protected override Task OnInitializedAsync() => LoadAsync();

        protected override async Task ReadAsync(CancellationToken cancellationToken) => _text = await Server.InvokeAsync<string>(READ, ARGUMENTS, cancellationToken);

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Refusal?.ToString() ?? (CopiedAt is null ? _text : $"{_text} (copy)"));
    }

    /// <summary>A server that answers every read with one text, as Hasana would send it.</summary>
    private sealed class TextServer : IRemoteServiceInvoker
    {
        private TaskCompletionSource<string>? _held;

        public string Text { get; set; } = string.Empty;

        public int ReadCount { get; private set; }

        /// <summary>Holds the next read until the returned source completes, which then answers every later one too.</summary>
        public TaskCompletionSource<string> Hold() => _held = new TaskCompletionSource<string>();

        /// <summary>Answers later reads with <paramref name="text" /> again, those held staying so.</summary>
        public void Release(string text)
        {
            _held = null;
            Text = text;
        }

        public async Task<TResult> InvokeAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken) =>
            (await AskAsync<TResult>(route, arguments, cancellationToken)).Value;

        public async Task<RemoteAnswer<TResult>> AskAsync<TResult>(string route, JsonElement[] arguments, CancellationToken cancellationToken)
        {
            ReadCount++;
            string text = _held is { } held ? await held.Task : Text;
            byte[] json = route == LIST ? JsonSerializer.SerializeToUtf8Bytes<string[]>([text]) : JsonSerializer.SerializeToUtf8Bytes(text);
            return new RemoteAnswer<TResult>(JsonSerializer.Deserialize<TResult>(json)!, json);
        }

        public Task InvokeAsync(string route, JsonElement[] arguments, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
