using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.PasswordResets;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a password reset link is emailed to one person.</summary>
public sealed class PasswordResetWaitTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NEW_PASSWORD = "a brand new passphrase";
    private static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MOMENT = TimeSpan.FromSeconds(1);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _omar = $"omar.{postgres.NextUniqueId()}@alnoor.example";
    private readonly Outbox _outbox = new();
    private TestWorkspace _workspace = null!;
    private int _sentBefore;

    private HasanaSession Server => _workspace.Server;

    private IPasswordResetService Resets => Server.Api<IPasswordResetService>();

    /// <summary>How many reset links were emailed.</summary>
    private int SentCount => _outbox.SentTo(_omar).Count - _sentBefore;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres, HasanaServer.Email(_outbox));
        SentInvite sent = await Server.Api<IInviteService>(_workspace.Admin.Browser).InviteAsync(new InviteForm { Name = "Omar Haddad", Email = _omar }, Ct);
        await Server.Api<IInviteService>().AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        _sentBefore = _outbox.SentTo(_omar).Count;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Within_five_minutes_nothing_more_is_sent_and_the_link_already_sent_keeps_working()
    {
        await RequestAsync();
        Server.Clock.Advance(TimeSpan.FromMinutes(5) - MOMENT);

        await RequestAsync();

        Assert.Equal(1, SentCount);
        await ResetAsync(_outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task After_five_minutes_a_new_link_is_sent_and_replaces_the_one_before()
    {
        await RequestAsync();
        string first = _outbox.LastTokenTo(_omar);
        Server.Clock.Advance(TimeSpan.FromMinutes(5));

        await RequestAsync();

        Assert.Equal(2, SentCount);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(first));
        await ResetAsync(_outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task Of_many_requests_at_once_one_sends_a_link_that_works()
    {
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => RequestAsync()));

        Assert.Equal(1, SentCount);
        await ResetAsync(_outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_used_link_does_not_hold_up_a_new_one()
    {
        await RequestAsync();
        await ResetAsync(_outbox.LastTokenTo(_omar));

        await RequestAsync();

        Assert.Equal(2, SentCount);
    }

    [Fact]
    public async Task An_email_that_failed_to_send_does_not_hold_up_a_new_one()
    {
        using (_outbox.FailFor(_omar))
            await RequestAsync();
        Assert.Equal(0, SentCount);

        await RequestAsync();

        await ResetAsync(_outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task An_email_server_that_never_answers_is_given_up_on_and_does_not_hold_up_a_new_link()
    {
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        _outbox.WhileSending = async _ =>
        {
            sending.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, Ct);
        };
        Task request = RequestAsync();
        await sending.Task.WaitAsync(LIMIT, Ct);

        Server.Clock.Advance(PasswordResetService.SEND_LIMIT);

        await request.WaitAsync(LIMIT, Ct);
        _outbox.WhileSending = null;
        await RequestAsync();
        Assert.Equal(1, SentCount);
    }

    [Fact]
    public async Task A_caller_who_leaves_does_not_stop_the_email()
    {
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource<bool> sent = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        _outbox.WhileSending = async stopped =>
        {
            sending.SetResult();
            await Task.Delay(TimeSpan.FromMilliseconds(500), TimeProvider.System, CancellationToken.None);
            sent.SetResult(!stopped.IsCancellationRequested);
        };
        Task request = Resets.RequestAsync(new PasswordResetRequest { Email = _omar }, caller.Token);
        await sending.Task.WaitAsync(LIMIT, Ct);

        await caller.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.True(await sent.Task.WaitAsync(LIMIT, Ct));
    }

    private Task RequestAsync() => Resets.RequestAsync(new PasswordResetRequest { Email = _omar }, Ct);

    private Task ResetAsync(string token) =>
        Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = token, Password = NEW_PASSWORD }, Ct);
}
