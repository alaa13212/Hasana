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
}
