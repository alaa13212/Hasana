using System.Threading.Channels;
using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Tests;

public sealed class JoinedReadsTests
{
    private const string KEY = "Spring release";

    private static readonly AsyncLocal<string?> CALLER = new();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly JoinedReads<string, int> _reads = new();
    private readonly Channel<TaskCompletionSource<int>> _begun = Channel.CreateUnbounded<TaskCompletionSource<int>>();

    [Fact]
    public async Task Those_who_ask_while_two_reads_run_share_one_that_begins_after_they_asked()
    {
        Task<int>[] first = [AskAsync(), AskAsync()];
        TaskCompletionSource<int>[] running = [await BeganAsync(), await BeganAsync()];
        Task<int>[] later = [AskAsync(), AskAsync(), AskAsync()];
        Assert.False(_begun.Reader.TryRead(out _));

        running[0].SetResult(1);
        TaskCompletionSource<int> shared = await BeganAsync();
        running[1].SetResult(2);
        shared.SetResult(3);

        int[] answers = await Task.WhenAll(first);
        Assert.Equal(3, answers.Sum());
        Assert.All(await Task.WhenAll(later), answer => Assert.Equal(3, answer));
        Assert.False(_begun.Reader.TryRead(out _));
    }

    [Fact]
    public async Task An_answer_is_not_kept_for_who_asks_later()
    {
        foreach (int answer in new[] { 1, 2 })
        {
            Task<int> asked = AskAsync();
            (await BeganAsync()).SetResult(answer);
            Assert.Equal(answer, await asked);
        }
    }

    [Fact]
    public async Task One_who_leaves_does_not_end_the_read_for_the_others()
    {
        Task<int>[] first = [AskAsync(), AskAsync()];
        TaskCompletionSource<int>[] running = [await BeganAsync(), await BeganAsync()];
        using CancellationTokenSource leaving = new();
        Task<int> left = _reads.ReadAsync(KEY, ReadAsync, leaving.Token);
        Task<int> stayed = AskAsync();

        await leaving.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => left);
        foreach (TaskCompletionSource<int> read in running)
            read.SetResult(1);

        await Task.WhenAll(first);
        (await BeganAsync()).SetResult(3);

        Assert.Equal(3, await stayed);
    }

    [Fact]
    public async Task A_read_that_fails_fails_for_those_who_share_it_and_the_next_begins_afresh()
    {
        Task<int>[] first = [AskAsync(), AskAsync()];
        TaskCompletionSource<int>[] running = [await BeganAsync(), await BeganAsync()];
        Task<int>[] sharing = [AskAsync(), AskAsync()];
        foreach (TaskCompletionSource<int> read in running)
            read.SetResult(1);

        await Task.WhenAll(first);
        (await BeganAsync()).SetException(new TimeoutException());
        foreach (Task<int> shared in sharing)
            await Assert.ThrowsAsync<TimeoutException>(() => shared);

        Task<int> next = AskAsync();
        (await BeganAsync()).SetResult(4);
        Assert.Equal(4, await next);
    }

    [Fact]
    public async Task A_read_knows_nothing_of_who_asked()
    {
        CALLER.Value = "Lina Haddad";
        string? seen = await new JoinedReads<string, string?>().ReadAsync(KEY, () => Task.FromResult<string?>(CALLER.Value), Ct);
        Assert.Null(seen);
        Assert.Equal("Lina Haddad", CALLER.Value);
    }

    private Task<int> AskAsync() => _reads.ReadAsync(KEY, ReadAsync, Ct);

    private Task<int> ReadAsync()
    {
        TaskCompletionSource<int> answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _begun.Writer.TryWrite(answer);
        return answer.Task;
    }

    /// <summary>The answer to give to the next read that begins.</summary>
    private ValueTask<TaskCompletionSource<int>> BeganAsync() => _begun.Reader.ReadAsync(Ct);
}
