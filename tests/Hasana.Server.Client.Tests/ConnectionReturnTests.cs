using Hasana.Application.Refusals;
using Hasana.Server.Client.Offline;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class ConnectionReturnTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new();
    private readonly Connection _connection;
    private readonly ConnectionReturn _return;
    private readonly Queue<Func<Task>> _invoked = new();
    private int _forgottenCount;

    public ConnectionReturnTests()
    {
        _connection = new Connection(_clock);
        _return = new ConnectionReturn(_connection, _clock, work =>
        {
            _invoked.Enqueue(work);
            return Task.CompletedTask;
        }, () =>
        {
            _forgottenCount++;
            return Task.CompletedTask;
        });
    }

    public void Dispose() => _return.Dispose();

    [Fact]
    public async Task A_refusal_whose_connection_is_lost_while_it_is_read_stays_until_the_connection_is_back()
    {
        _return.AwaitAfter(new RefusedException(Refusal.NoConnection));
        _connection.Lose();
        _clock.Advance(ConnectionReturn.TIME_TO_READ);
        await RunAsync();
        Assert.Equal(0, _forgottenCount);

        _connection.Answer();
        await RunAsync();

        Assert.Equal(1, _forgottenCount);
    }

    [Theory]
    [InlineData(Refusal.WrongEmailOrPassword)]
    [InlineData(null)]
    public async Task What_took_the_place_of_the_refusal_as_the_connection_came_back_is_not_forgotten(Refusal? since)
    {
        _connection.Lose();
        _return.AwaitAfter(new RefusedException(Refusal.NoConnection));
        _connection.Answer();

        if (since is { } refusal)
            _return.AwaitAfter(new RefusedException(refusal));
        else
            _return.Dispose();

        await RunAsync();

        Assert.Equal(0, _forgottenCount);
    }

    [Fact]
    public async Task Nothing_is_awaited_for_a_component_that_left()
    {
        _return.Dispose();
        _return.AwaitAfter(new RefusedException(Refusal.NoConnection));

        _clock.Advance(ConnectionReturn.TIME_TO_READ);
        await RunAsync();

        Assert.Equal(0, _forgottenCount);
    }

    /// <summary>Runs what waited for the component's turn.</summary>
    private async Task RunAsync()
    {
        while (_invoked.TryDequeue(out Func<Task>? work))
            await work();
    }
}
