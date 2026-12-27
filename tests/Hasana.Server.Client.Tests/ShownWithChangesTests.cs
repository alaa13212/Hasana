using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class ShownWithChangesTests
{
    private readonly ShownWithChanges<string> _changes = new(() => { });

    [Fact]
    public async Task A_change_shows_before_it_is_sent()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        TaskCompletionSource sent = new();

        Task making = _changes.MakeAsync(shown => shown + "b", () => sent.Task);

        Assert.Equal(("a", "ab"), (_changes.Read, _changes.Shown));
        sent.SetResult();
        await making;
        Assert.Equal("ab", _changes.Shown);
    }

    [Fact]
    public async Task Changes_are_sent_one_after_another_in_the_order_made()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        TaskCompletionSource first = new();
        List<string> sent = [];

        Task one = _changes.MakeAsync(shown => shown + "b", async () =>
        {
            sent.Add("b");
            await first.Task;
        });
        Task two = _changes.MakeAsync(shown => shown + "c", () =>
        {
            sent.Add("c");
            return Task.CompletedTask;
        });

        Assert.Equal("abc", _changes.Shown);
        Assert.Equal(["b"], sent);
        first.SetResult();
        await Task.WhenAll(one, two);
        Assert.Equal(["b", "c"], sent);
    }

    [Fact]
    public async Task A_change_that_fails_is_taken_back_alone()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        TaskCompletionSource first = new();

        Task refused = _changes.MakeAsync(shown => shown + "b", () => first.Task);
        Task kept = _changes.MakeAsync(shown => shown + "c", () => Task.CompletedTask);
        first.SetException(new InvalidOperationException());

        await Assert.ThrowsAsync<InvalidOperationException>(() => refused);
        await kept;
        Assert.Equal("ac", _changes.Shown);
    }

    [Fact]
    public async Task A_read_that_began_before_a_change_was_sent_keeps_the_change_and_a_later_one_replaces_it()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        TaskCompletionSource<string> early = new();
        Task reading = _changes.ReadAsync(() => early.Task);
        await _changes.MakeAsync(shown => shown + "b", () => Task.CompletedTask);

        early.SetResult("x");
        await reading;
        Assert.Equal("xb", _changes.Shown);

        await _changes.ReadAsync(() => Task.FromResult("done"));
        Assert.Equal("done", _changes.Shown);
    }

    [Fact]
    public async Task A_read_that_answers_after_a_later_one_is_ignored()
    {
        TaskCompletionSource<string> early = new();
        Task reading = _changes.ReadAsync(() => early.Task);
        await _changes.ReadAsync(() => Task.FromResult("new"));

        early.SetResult("old");
        await reading;

        Assert.Equal("new", _changes.Shown);
    }

    [Fact]
    public async Task Undoing_a_change_shows_what_was_before_at_once_and_sends_after_the_change()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        TaskCompletionSource sending = new();
        TaskCompletionSource undone = new();
        bool isUndoSent = false;
        Task making = _changes.MakeAsync(shown => shown + "b", () => sending.Task);
        SentChange sent = SentChange.Of(making);
        Task later = _changes.MakeAsync(shown => shown + "c", () => Task.CompletedTask);

        Task undoing = sent.UndoAsync(() =>
        {
            isUndoSent = true;
            return undone.Task;
        });

        Assert.Equal("ac", _changes.Shown);
        Assert.False(isUndoSent);
        sending.SetResult();
        await making;
        Assert.True(isUndoSent);
        undone.SetResult();
        await Task.WhenAll(undoing, later);
        Assert.Equal("ac", _changes.Shown);
    }

    [Fact]
    public async Task A_refused_undoing_shows_the_change_again()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        Task making = _changes.MakeAsync(shown => shown + "b", () => Task.CompletedTask);
        await making;
        TaskCompletionSource undone = new();

        Task undoing = SentChange.Of(making).UndoAsync(() => undone.Task);
        Assert.Equal("a", _changes.Shown);

        undone.SetException(new InvalidOperationException());
        await Assert.ThrowsAsync<InvalidOperationException>(() => undoing);
        Assert.Equal("ab", _changes.Shown);
    }

    [Fact]
    public async Task What_is_read_while_a_change_is_undone_shows_without_the_change()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        Task making = _changes.MakeAsync(shown => shown + "b", () => Task.CompletedTask);
        await making;
        TaskCompletionSource undone = new();
        Task undoing = SentChange.Of(making).UndoAsync(() => undone.Task);

        await _changes.ReadAsync(() => Task.FromResult("ab"));
        Assert.Equal("a", _changes.Shown);

        undone.SetResult();
        await undoing;
        await _changes.ReadAsync(() => Task.FromResult("done"));
        Assert.Equal("done", _changes.Shown);
    }

    [Fact]
    public async Task Undoing_a_change_that_is_refused_itself_sends_nothing()
    {
        await _changes.ReadAsync(() => Task.FromResult("a"));
        TaskCompletionSource sending = new();
        Task making = _changes.MakeAsync(shown => shown + "b", () => sending.Task);

        Task undoing = SentChange.Of(making).UndoAsync(() => throw new InvalidOperationException());
        sending.SetException(new TimeoutException());

        await Assert.ThrowsAsync<TimeoutException>(() => making);
        await undoing;
        Assert.Equal("a", _changes.Shown);
    }

    [Fact]
    public async Task What_something_else_read_is_shown_with_the_changes_still_on_their_way()
    {
        _changes.Take("a");
        TaskCompletionSource sent = new();
        Task making = _changes.MakeAsync(shown => shown + "b", () => sent.Task);

        _changes.Take("x");
        Assert.Equal("xb", _changes.Shown);

        sent.SetResult();
        await making;
        _changes.Take("xb");
        Assert.Equal("xb", _changes.Shown);
    }

    [Fact]
    public async Task A_change_something_else_sends_is_taken_back_quietly_when_that_fails()
    {
        _changes.Take("a");
        TaskCompletionSource sending = new();

        Task following = _changes.FollowAsync(shown => shown + "b", sending.Task);
        Assert.Equal("ab", _changes.Shown);
        sending.SetException(new InvalidOperationException());
        await following;

        Assert.Equal("a", _changes.Shown);
    }

    [Fact]
    public async Task Each_change_made_is_told_with_what_it_changed_and_its_sending()
    {
        List<MadeChange<string>> made = [];
        ShownWithChanges<string> changes = new(() => { }, made.Add);
        await changes.MakeAsync(shown => shown + "b", () => Task.CompletedTask);
        Assert.Empty(made);
        changes.Take("a");

        await changes.MakeAsync(shown => shown + "c", () => Task.CompletedTask);

        MadeChange<string> told = Assert.Single(made);
        Assert.Equal(("a", "ac"), (told.Before, told.After));
        await told.Sending;
    }

    [Fact]
    public async Task What_the_server_answers_a_change_with_takes_its_place()
    {
        _changes.Take("a");
        TaskCompletionSource<string> answer = new();

        Task exchanging = _changes.ExchangeAsync(shown => shown + "b", () => answer.Task);
        Assert.Equal("ab", _changes.Shown);
        answer.SetResult("abc");
        await exchanging;

        Assert.Equal("abc", _changes.Shown);
    }

    [Fact]
    public async Task A_change_that_was_not_sent_after_all_is_taken_back_quietly()
    {
        _changes.Take("a");
        TaskCompletionSource<bool> asking = new();

        Task trying = _changes.TryMakeAsync(shown => shown + "b", () => asking.Task);
        Assert.Equal("ab", _changes.Shown);
        asking.SetResult(false);
        await trying;

        Assert.Equal("a", _changes.Shown);
    }
}
