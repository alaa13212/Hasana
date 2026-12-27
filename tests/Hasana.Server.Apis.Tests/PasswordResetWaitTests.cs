using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.Jobs;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.PasswordResets;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>How often a password reset link is emailed to one person.</summary>
public sealed class PasswordResetWaitTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string NEW_PASSWORD = "a brand new passphrase";
    private static readonly TimeSpan LIMIT = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan MOMENT = TimeSpan.FromSeconds(1);
    private static readonly JobLane LANE = new([JobRunner<SendPasswordReset>.Type], false);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _omar = $"omar.{postgres.NextUniqueId()}@alnoor.example";
    private TestWorkspace _workspace = null!;
    private int _sentBefore;

    private HasanaSession Server => _workspace.Server;

    private Outbox Outbox => Server.Outbox;

    /// <summary>How many reset links were emailed.</summary>
    private int SentCount => Outbox.SentTo(_omar).Count - _sentBefore;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebWithEmail);
        SentInvite sent = await Server.Api<IInviteService>(_workspace.Admin.Browser).InviteAsync(new InviteForm { Name = "Omar Haddad", Email = _omar }, Ct);
        await Server.Api<IInviteService>().AcceptAsync(InviteTests.Accept(sent.Token), Ct);
        _sentBefore = Outbox.SentTo(_omar).Count;
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Within_five_minutes_nothing_more_is_sent_and_the_link_already_sent_keeps_working()
    {
        await RequestAsync();
        Server.Clock.Advance(TimeSpan.FromMinutes(5) - MOMENT);

        await RequestAsync();

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task After_five_minutes_a_new_link_is_sent_and_replaces_the_one_before()
    {
        await RequestAsync();
        string first = Outbox.LastTokenTo(_omar);
        Server.Clock.Advance(TimeSpan.FromMinutes(5));

        await RequestAsync();

        Assert.Equal(2, SentCount);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPasswordResetLink, () => ResetAsync(first));
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task Of_many_requests_at_once_one_sends_a_link_that_works()
    {
        await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => RequestAsync()));

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_used_link_does_not_hold_up_a_new_one()
    {
        await RequestAsync();
        await ResetAsync(Outbox.LastTokenTo(_omar));

        await RequestAsync();

        Assert.Equal(2, SentCount);
    }

    [Fact]
    public async Task An_email_that_failed_to_send_does_not_hold_up_a_new_one()
    {
        using (Outbox.FailFor(_omar))
            await RequestAsync();
        Assert.Equal(0, SentCount);

        await RequestAsync();

        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task An_email_server_that_never_answers_is_given_up_on_and_does_not_hold_up_a_new_link()
    {
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Outbox.WhileSending = async _ =>
        {
            sending.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, Ct);
        };
        Task request = RequestAsync();
        await sending.Task.WaitAsync(LIMIT, Ct);

        Server.Clock.Advance(SendPasswordResetHandler.SEND_LIMIT);

        await request.WaitAsync(LIMIT, Ct);
        Outbox.WhileSending = null;
        await RequestAsync();
        Assert.Equal(1, SentCount);
    }

    [Fact]
    public async Task While_a_link_is_on_its_way_no_other_is_sent()
    {
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Outbox.WhileSending = _ =>
        {
            sending.TrySetResult();
            return answered.Task;
        };
        await QueueAsync();
        await QueueAsync();
        using JobWorker other = ActivatorUtilities.CreateInstance<JobWorker>(Server.Services);
        Task<bool> first = other.TryRunNextAsync(LANE, Ct);
        await sending.Task.WaitAsync(LIMIT, Ct);

        using JobWorker worker = ActivatorUtilities.CreateInstance<JobWorker>(Server.Services);
        Assert.True(await worker.TryRunNextAsync(LANE, Ct).WaitAsync(LIMIT, Ct));

        answered.SetResult();
        await first.WaitAsync(LIMIT, Ct);
        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_link_whose_worker_stopped_while_sending_is_sent_by_the_next()
    {
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        using CancellationTokenSource stopping = CancellationTokenSource.CreateLinkedTokenSource(Ct);
        Outbox.WhileSending = async stopped =>
        {
            sending.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, stopped);
        };
        await QueueAsync();
        using JobWorker worker = ActivatorUtilities.CreateInstance<JobWorker>(Server.Services);
        Task<bool> run = worker.TryRunNextAsync(LANE, stopping.Token);
        await sending.Task.WaitAsync(LIMIT, Ct);

        await stopping.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run);

        Outbox.WhileSending = null;
        await Server.SendPasswordResetsAsync();
        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_link_whose_worker_was_killed_while_sending_is_sent_when_its_job_runs_again()
    {
        await using (HasanaDbContext db = Server.OpenDatabase())
        {
            long omar = await db.People.Where(person => person.Email == _omar).Select(person => person.Id).SingleAsync(Ct);
            db.PasswordResets.Add(new PasswordReset { PersonId = omar, TokenHash = SecretToken.Create().Hash, ExpiresAt = Server.Clock.GetUtcNow() + PasswordResetLink.LIFETIME });
            await db.SaveChangesAsync(Ct);
        }

        Server.Clock.Advance(JobLeases.LEASE);
        await RequestAsync();

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    private Task QueueAsync() => Server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = _omar }, Ct);

    private Task RequestAsync() => Server.RequestPasswordResetAsync(_omar);

    private Task ResetAsync(string token) =>
        Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = token, Password = NEW_PASSWORD }, Ct);
}
