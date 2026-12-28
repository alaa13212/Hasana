using System.Net;
using Hasana.Application.Invites;
using Hasana.Application.Jobs;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.PasswordResets;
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
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> first = await StartSendingUntilAsync(answered.Task);
        await QueueAsync();

        Assert.True(await RunNextAsync());

        answered.SetResult();
        await first.WaitAsync(LIMIT, Ct);
        await RunAllUntilAfterTheWaitAsync();
        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_request_that_waits_for_a_link_on_its_way_is_sent_at_once_when_that_link_fails()
    {
        TaskCompletionSource answered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<bool> first = await StartSendingUntilAsync(answered.Task);
        await QueueAsync();
        Assert.True(await RunNextAsync());

        answered.SetException(new InvalidOperationException("The test SMTP server is unreachable."));
        await first.WaitAsync(LIMIT, Ct);
        Outbox.WhileSending = null;

        Assert.True(await RunNextAsync());
        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_request_made_after_a_link_was_used_is_sent_though_the_email_server_confirms_that_link_only_then()
    {
        TaskCompletionSource delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        TaskCompletionSource confirmed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Outbox.WhileConfirming = _ =>
        {
            delivered.TrySetResult();
            return confirmed.Task;
        };
        await QueueAsync();
        Task<bool> first = RunNextAsync();
        await delivered.Task.WaitAsync(LIMIT, Ct);
        await ResetAsync(Outbox.LastTokenTo(_omar));
        Server.Clock.Advance(MOMENT);
        await QueueAsync();

        confirmed.SetResult();
        await first.WaitAsync(LIMIT, Ct);
        Outbox.WhileConfirming = null;

        Assert.True(await RunNextAsync());
        Assert.Equal(2, SentCount);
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
        await QueueAsync();
        await RunKilledWorkerAsync(false);
        Assert.Equal(0, SentCount);

        Server.Clock.Advance(JobLeases.LEASE);
        await Server.SendPasswordResetsAsync();

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_link_delivered_just_before_its_worker_was_killed_keeps_working_and_holds_up_a_new_one()
    {
        await QueueAsync();
        await RunKilledWorkerAsync(true);
        Server.Clock.Advance(PasswordResetLink.RESEND_WAIT - MOMENT);

        await QueueAsync();
        Assert.True(await RunNextAsync());

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_failed_link_the_database_still_counts_as_emailed_is_logged_and_sent_again_after_the_wait()
    {
        await QueueAsync();
        Server.Clock.Advance(MOMENT);
        using (Outbox.FailFor(_omar))
        {
            using FailingWrites failing = FailingWrites.Of(Server, "UPDATE password_resets ");
            Assert.True(await RunNextAsync());
        }

        Assert.True(Server.Log.Has("Password reset email to PersonId="));

        Server.Clock.Advance(JobLeases.RetryDelay(1));
        Assert.True(await RunNextAsync());
        Assert.False(await RunNextAsync());
        Assert.Equal(0, SentCount);

        Server.Clock.Advance(PasswordResetLink.RESEND_WAIT);
        Assert.True(await RunNextAsync());
        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_link_whose_delivery_is_confirmed_too_late_works()
    {
        TaskCompletionSource delivered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Outbox.WhileConfirming = async stopped =>
        {
            delivered.SetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, TimeProvider.System, stopped);
        };
        Task request = RequestAsync();
        await delivered.Task.WaitAsync(LIMIT, Ct);

        Server.Clock.Advance(SendPasswordResetHandler.SEND_LIMIT);
        await request.WaitAsync(LIMIT, Ct);

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task Requests_that_waited_together_are_tried_once_when_sending_fails()
    {
        int tries = 0;
        Outbox.WhileSending = _ =>
        {
            tries++;
            throw new InvalidOperationException("The test SMTP server is unreachable.");
        };
        for (int index = 0; index < 5; index++)
            await QueueAsync();

        await Server.SendPasswordResetsAsync();

        Assert.Equal(1, tries);
    }

    [Fact]
    public async Task A_request_older_than_a_link_lasts_sends_nothing_unless_it_is_made_again()
    {
        await QueueAsync();
        Server.Clock.Advance(PasswordResetLink.LIFETIME + MOMENT);
        await Server.SendPasswordResetsAsync();
        Assert.Equal(0, SentCount);

        await QueueAsync();
        Server.Clock.Advance(PasswordResetLink.LIFETIME + MOMENT);
        await RequestAsync();
        Assert.Equal(1, SentCount);
    }

    [Fact]
    public async Task A_request_whose_worker_was_killed_before_making_a_link_is_served_by_the_link_of_a_later_one()
    {
        await QueueAsync();
        await RunWorkerKilledAtStartAsync();
        Server.Clock.Advance(TimeSpan.FromMinutes(1));

        await QueueAsync();
        Assert.True(await RunNextAsync());
        Assert.Equal(1, SentCount);

        await RunAllUntilAfterTheWaitAsync();
        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_link_whose_worker_was_killed_once_the_email_was_handed_over_is_not_sent_again(bool isUsed)
    {
        FailingWrites? killed = null;
        Outbox.WhileConfirming = _ =>
        {
            killed = FailingWrites.Of(Server, "WHERE j.id = @");
            return Task.CompletedTask;
        };
        await QueueAsync();
        Assert.True(await RunNextAsync());
        Outbox.WhileConfirming = null;
        Assert.NotNull(killed);
        killed.Dispose();
        Assert.Equal(1, SentCount);
        if (isUsed)
            await ResetAsync(Outbox.LastTokenTo(_omar));

        await RunAllUntilAfterTheWaitAsync();

        Assert.Equal(1, SentCount);
    }

    [Fact]
    public async Task A_link_the_database_could_not_count_as_handed_over_is_logged_and_not_sent_again()
    {
        await QueueAsync();
        using (FailingWrites.Of(Server, "SET is_handed_over"))
            Assert.True(await RunNextAsync());

        Assert.True(Server.Log.Has("could not be recorded as handed over"));
        await RunAllUntilAfterTheWaitAsync();
        Assert.Equal(1, SentCount);
    }

    [Fact]
    public async Task Requests_made_around_a_worker_killed_while_sending_send_one_link_after_the_wait()
    {
        await QueueAsync();
        await RunKilledWorkerAsync(false);
        Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await QueueAsync();
        Assert.True(await RunNextAsync());
        await QueueAsync();
        Assert.True(await RunNextAsync());
        Assert.Equal(0, SentCount);

        await RunAllUntilAfterTheWaitAsync();

        Assert.Equal(1, SentCount);
        await ResetAsync(Outbox.LastTokenTo(_omar));
    }

    [Fact]
    public async Task A_new_request_is_sent_at_once_while_a_failed_one_waits_to_run_again()
    {
        await QueueAsync();
        using (FailingWrites.Of(Server, "INSERT INTO password_resets "))
            Assert.True(await RunNextAsync());
        Assert.False(await RunNextAsync());

        await QueueAsync();
        Assert.True(await RunNextAsync());

        Assert.Equal(1, SentCount);
        await RunAllUntilAfterTheWaitAsync();
        Assert.Equal(1, SentCount);
    }

    /// <summary>Starts to send a link that the email server answers when <paramref name="answer" /> ends, and returns the running job once the email is on its way.</summary>
    private async Task<Task<bool>> StartSendingUntilAsync(Task answer)
    {
        TaskCompletionSource sending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Outbox.WhileSending = _ =>
        {
            sending.TrySetResult();
            return answer;
        };
        await QueueAsync();
        Task<bool> run = RunNextAsync();
        await sending.Task.WaitAsync(LIMIT, Ct);
        return run;
    }

    /// <summary>Runs the next job on a worker that is killed before it makes a link.</summary>
    private async Task RunWorkerKilledAtStartAsync()
    {
        await using AsyncServiceScope scope = Server.Services.CreateAsyncScope();
        Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IJobLeases>().ClaimNextAsync(LANE, Ct));
    }

    /// <summary>Runs every job that comes due until well after the claims of killed workers and the wait for a new link have ended.</summary>
    private async Task RunAllUntilAfterTheWaitAsync()
    {
        for (int minute = 0; minute < 15; minute++)
        {
            Server.Clock.Advance(TimeSpan.FromMinutes(1));
            while (await RunNextAsync())
            {
            }
        }
    }

    /// <summary>Runs the next job on a worker that is killed while it sends the email, just after or before the email is delivered.</summary>
    private async Task RunKilledWorkerAsync(bool isDelivered)
    {
        FailingWrites? killed = null;
        Outbox.WhileSending = _ =>
        {
            killed = FailingWrites.OfEverything(Server);
            return isDelivered ? Task.CompletedTask : throw new InvalidOperationException("The worker was killed.");
        };
        Assert.True(await RunNextAsync());
        Outbox.WhileSending = null;
        Assert.NotNull(killed);
        killed.Dispose();
    }

    private async Task<bool> RunNextAsync()
    {
        using JobWorker worker = ActivatorUtilities.CreateInstance<JobWorker>(Server.Services);
        return await worker.TryRunNextAsync(LANE, Ct).WaitAsync(LIMIT, Ct);
    }

    private Task QueueAsync() => Server.Api<IPasswordResetService>().RequestAsync(new PasswordResetRequest { Email = _omar }, Ct);

    private Task RequestAsync() => Server.RequestPasswordResetAsync(_omar);

    private Task ResetAsync(string token) =>
        Server.Api<IPasswordResetService>(new CookieContainer()).ResetAsync(new PasswordResetForm { Token = token, Password = NEW_PASSWORD }, Ct);
}
