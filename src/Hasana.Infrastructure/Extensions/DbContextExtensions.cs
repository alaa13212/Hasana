using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace Hasana.Infrastructure.Extensions;

internal static class DbContextExtensions
{
    /// <summary>The advisory lock that keeps changes to the import from Asana and its Raw crawl apart.</summary>
    private const long IMPORT_LOCK_KEY = 0x48_41_53_41_4E_49;

    /// <summary>The advisory lock that keeps the changes that add dependencies apart.</summary>
    private const long DEPENDENCY_LOCK_KEY = 0x48_41_53_41_4E_43;

    /// <summary>The advisory lock that keeps the changes that nest portfolios apart.</summary>
    private const long PORTFOLIO_NESTING_LOCK_KEY = 0x48_41_53_41_4E_50;

    /// <summary>The advisory lock that keeps the changes that put goals under goals apart.</summary>
    private const long GOAL_NESTING_LOCK_KEY = 0x48_41_53_41_4E_4F;

    /// <summary>The advisory lock that keeps changes to the keys to Cloudflare Turnstile apart.</summary>
    private const long TURNSTILE_LOCK_KEY = 0x48_41_53_41_4E_54;

    /// <summary>The advisory lock that keeps changes to the connection to Slack, to Slack links, to ties, to Daily checks and to the organisation's settings apart.</summary>
    private const long SLACK_LOCK_KEY = 0x48_41_53_41_4E_53;

    /// <summary>How many times a change is made again before a conflict is given up on.</summary>
    private const int MAX_ATTEMPTS = 50;

    /// <summary>The advisory lock that keeps connecting a client apart from blocking one, deactivating a person and ending a person's other access.</summary>
    private const long CLIENT_BLOCK_LOCK_KEY = 0x48_41_53_41_4E_42;

    /// <summary>The class of the two-key advisory locks that keep two trades of one provider refresh token apart.</summary>
    private const int PROVIDER_TOKEN_LOCK_CLASS = 0x48_41_53_54;

    /// <summary>The class of the two-key advisory locks that keep two sendings of Outside requests from one connection apart.</summary>
    private const int VISITOR_CONNECTION_LOCK_CLASS = 0x48_41_53_56;

    /// <summary>The class of the two-key advisory locks that keep two changes to the requests for a password reset link to one email apart.</summary>
    private const int RESET_REQUEST_LOCK_CLASS = 0x48_41_53_52;

    /// <summary>What names the open change; null outside a transaction.</summary>
    public static Guid? ChangeId(this DbContext db) => db.Database.CurrentTransaction?.TransactionId;

    /// <summary>
    ///     Runs <paramref name="change" />, which reads what it changes and saves it, again on fresh data while another save of the
    ///     same rows wins the race.
    /// </summary>
    public static async Task ChangeResolvingConflictsAsync(this DbContext db, Func<Task> change)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await change();
            return;
        }

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await change();
                return;
            }
            catch (Exception exception) when (attempt < MAX_ATTEMPTS && IsLostRace(exception))
            {
                db.ChangeTracker.Clear();
                (db as HasanaDbContext)?.ForgetSharedReads();
            }
        }
    }

    /// <summary>
    ///     Runs <paramref name="change" /> in one transaction that holds the rows <paramref name="hold" /> locks; it reads what it
    ///     changes and saves it, and is run again as in <see cref="ChangeResolvingConflictsAsync" />. Inside the open transaction of
    ///     <see cref="ChangeTogetherAsync" /> it joins that transaction, which commits and is run again as a whole.
    /// </summary>
    public static async Task ChangeHoldingAsync(this DbContext db, FormattableString hold, Func<Task> change)
    {
        if (db.Database.CurrentTransaction is not null)
        {
            await db.Database.ExecuteSqlAsync(hold);
            await change();
            return;
        }

        await db.ChangeResolvingConflictsAsync(async () =>
        {
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync();
            await db.Database.ExecuteSqlAsync(hold);
            await change();
            await transaction.CommitAsync();
        });
    }

    /// <summary>
    ///     Runs <paramref name="steps" />, each a change of its own that joins one transaction, so a refusal in any of them leaves
    ///     nothing of the others; the whole is run again as in <see cref="ChangeResolvingConflictsAsync" />. Inside an open transaction it joins that
    ///     transaction, which commits and is run again as a whole.
    /// </summary>
    public static Task ChangeTogetherAsync(this DbContext db, Func<Task> steps) =>
        db.Database.CurrentTransaction is not null ? steps() : db.ChangeResolvingConflictsAsync(async () =>
        {
            await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync();
            await steps();
            await transaction.CommitAsync();
        });

    /// <summary>Has each wait for a lock fail after <paramref name="maxWait" /> until the open transaction ends.</summary>
    public static Task LimitLockWaitsAsync(this DbContext db, TimeSpan maxWait, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT set_config('lock_timeout', {((long)maxWait.TotalMilliseconds).ToInvariantString()}, true)", cancellationToken);

    /// <summary>As <see cref="ChangeHoldingAsync" />, holding the row of the organisation.</summary>
    public static Task ChangeHoldingOrganisationAsync(this DbContext db, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM organisations FOR NO KEY UPDATE", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, holding the row of the portfolio with <paramref name="portfolioId" />.</summary>
    public static Task ChangeHoldingPortfolioAsync(this DbContext db, long portfolioId, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM portfolios WHERE id = {portfolioId} FOR NO KEY UPDATE", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, holding the row of the goal with <paramref name="goalId" />.</summary>
    public static Task ChangeHoldingGoalAsync(this DbContext db, long goalId, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM goals WHERE id = {goalId} FOR NO KEY UPDATE", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, holding the row of the person with <paramref name="personId" />.</summary>
    public static Task ChangeHoldingPersonAsync(this DbContext db, long personId, Func<Task> change) =>
        db.ChangeHoldingAsync(PersonHold(personId), change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, holding the row of the team with <paramref name="teamId" />.</summary>
    public static Task ChangeHoldingTeamAsync(this DbContext db, long teamId, Func<Task> change) =>
        db.ChangeHoldingAsync(TeamHold(teamId), change);

    /// <summary>Holds the row of the person with <paramref name="personId" /> until the open transaction ends, as <see cref="ChangeHoldingPersonAsync" /> does.</summary>
    public static Task HoldPersonAsync(this DbContext db, long personId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(PersonHold(personId), cancellationToken);

    /// <summary>Holds the rows of the people with <paramref name="personIds" /> until the open transaction ends, as <see cref="HoldPersonAsync" /> does.</summary>
    public static Task HoldPeopleAsync(this DbContext db, long[] personIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = ANY({personIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    ///     As <see cref="HoldPeopleAsync" />, also holding the person with <paramref name="callerId" />, unless one of them, as <see cref="HoldPersonSharedAsync" /> does,
    ///     all in the order of their ids.
    /// </summary>
    public static Task HoldPeopleForAsync(this DbContext db, long callerId, long[] personIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             SELECT 1 FROM people WHERE id = ANY({personIds}) AND id <= {callerId} ORDER BY id FOR NO KEY UPDATE;
             SELECT 1 FROM people WHERE id = {callerId} FOR SHARE;
             SELECT 1 FROM people WHERE id = ANY({personIds}) AND id > {callerId} ORDER BY id FOR NO KEY UPDATE
             """,
            cancellationToken);

    /// <summary>
    ///     As <see cref="HoldPeopleForAsync" /> with one person, also waiting for the changes under way that refer to that person, by a foreign key or as <see cref="HoldNamedPeopleAsync" />
    ///     holds them, and keeping new ones from doing so.
    /// </summary>
    public static Task HoldPersonAloneForAsync(this DbContext db, long callerId, long personId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             SELECT 1 FROM people WHERE id = {personId} AND id <= {callerId} FOR UPDATE;
             SELECT 1 FROM people WHERE id = {callerId} FOR SHARE;
             SELECT 1 FROM people WHERE id = {personId} AND id > {callerId} FOR UPDATE
             """,
            cancellationToken);

    /// <summary>
    ///     Keeps the people with <paramref name="personIds" /> from being removed until the open transaction ends, as a foreign key to each does, waiting for a removal under way; other changes
    ///     of them go on.
    /// </summary>
    public static Task HoldNamedPeopleAsync(this DbContext db, long[] personIds, CancellationToken cancellationToken) => personIds.Length == 0
        ? Task.CompletedTask
        : db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = ANY({personIds}) ORDER BY id FOR KEY SHARE", cancellationToken);

    /// <summary>Holds the rows of the workspace admins until the open transaction ends, as <see cref="HoldPersonSharedAsync" /> does.</summary>
    public static Task HoldWorkspaceAdminsAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT 1 FROM people WHERE is_workspace_admin ORDER BY id FOR SHARE", cancellationToken);

    /// <summary>Holds the rows of the workspace admins and of the person with <paramref name="personId" /> until the open transaction ends, as <see cref="HoldPersonAsync" /> does.</summary>
    public static Task HoldWorkspaceAdminsAndAsync(this DbContext db, long personId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE is_workspace_admin OR id = {personId} ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    ///     Holds the row of the person with <paramref name="personId" /> until the open transaction ends, as <see cref="HoldPersonAsync" /> does, and those of the other workspace admins, as
    ///     <see cref="HoldPersonSharedAsync" /> does, all in the order of their ids.
    /// </summary>
    public static Task HoldPersonBesideAdminsAsync(this DbContext db, long personId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             SELECT 1 FROM people WHERE is_workspace_admin AND id < {personId} ORDER BY id FOR SHARE;
             SELECT 1 FROM people WHERE id = {personId} FOR NO KEY UPDATE;
             SELECT 1 FROM people WHERE is_workspace_admin AND id > {personId} ORDER BY id FOR SHARE
             """,
            cancellationToken);

    /// <summary>Holds the row of the person with the normalised <paramref name="email" />, if any has it, until the open transaction ends, as <see cref="HoldPersonAsync" /> does.</summary>
    public static Task HoldEmailAsync(this DbContext db, string email, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE email = {email} FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    ///     As <see cref="HoldEmailAsync" />, also holding the person with <paramref name="callerId" />, unless they have the email, as <see cref="HoldPersonSharedAsync" /> does,
    ///     both in the order of their ids.
    /// </summary>
    public static Task HoldEmailForAsync(this DbContext db, long callerId, string email, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(
            $"""
             SELECT 1 FROM people WHERE email = {email} AND id <= {callerId} FOR NO KEY UPDATE;
             SELECT 1 FROM people WHERE id = {callerId} FOR SHARE;
             SELECT 1 FROM people WHERE email = {email} AND id > {callerId} FOR NO KEY UPDATE
             """,
            cancellationToken);

    /// <summary>Holds the projects the people with <paramref name="personIds" /> own until the open transaction ends. Hold them before the people.</summary>
    public static Task HoldProjectsOwnedByAsync(this DbContext db, long[] personIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM projects WHERE owner_id = ANY({personIds}) ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    ///     Holds the rows of the person linked to <paramref name="subject" /> at the sign-in provider and of the one with the normalised
    ///     <paramref name="email" /> until the open transaction ends, as <see cref="HoldPeopleAsync" /> does.
    /// </summary>
    public static Task HoldProviderAccountAsync(this DbContext db, string subject, string email, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE provider_subject = {subject} OR email = {email} ORDER BY id FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    ///     Keeps any team from moving until the open transaction ends, waiting for a move that is being made; others may hold the tree
    ///     the same way meanwhile. Hold the people a change holds before it, as a move does, so that the two never wait for each other.
    /// </summary>
    public static Task HoldTeamTreeAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("LOCK TABLE teams IN SHARE MODE", cancellationToken);

    /// <summary>
    ///     Keeps the teams and account of the person with <paramref name="personId" /> from changing until the open transaction ends,
    ///     waiting for a change that is being made.
    /// </summary>
    public static Task HoldPersonSharedAsync(this DbContext db, long personId, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = {personId} FOR SHARE", cancellationToken);

    /// <summary>As <see cref="HoldPersonSharedAsync" />, for each of the people with <paramref name="personIds" />.</summary>
    public static Task HoldPeopleSharedAsync(this DbContext db, long[] personIds, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT 1 FROM people WHERE id = ANY({personIds}) ORDER BY id FOR SHARE", cancellationToken);

    /// <summary>
    ///     Keeps the Team source from switching until the open transaction ends, waiting for a switch that is being made; others may
    ///     hold it the same way meanwhile.
    /// </summary>
    public static Task HoldTeamSourceAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT 1 FROM organisations FOR KEY SHARE", cancellationToken);

    /// <summary>Holds the organisation's row until the open transaction ends, waiting for the changes that hold the Team source as <see cref="HoldTeamSourceAsync" /> does.</summary>
    public static Task HoldOrganisationAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT 1 FROM organisations FOR UPDATE", cancellationToken);

    /// <summary>Keeps the connected sign-in provider from changing until the open transaction ends, waiting for a change that is being made.</summary>
    public static Task HoldSignInProviderAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync("SELECT 1 FROM sign_in_providers FOR NO KEY UPDATE", cancellationToken);

    /// <summary>
    ///     As <see cref="ChangeHoldingAsync" />, holding the row of the authorization code with <paramref name="hash" />
    ///     while no client is being blocked, nobody deactivated and nobody's other access ended.
    /// </summary>
    public static Task ChangeHoldingCodeAsync(this DbContext db, string hash, Func<Task> change) => db.ChangeHoldingAsync(
        $"SELECT pg_advisory_xact_lock_shared({CLIENT_BLOCK_LOCK_KEY}); SELECT 1 FROM agent_authorization_codes WHERE hash = {hash} FOR UPDATE", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, holding the row of the agent connection with <paramref name="connectionId" />.</summary>
    public static Task ChangeHoldingConnectionAsync(this DbContext db, long connectionId, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT 1 FROM agent_connections WHERE id = {connectionId} FOR NO KEY UPDATE", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, while no connection is being made from a code.</summary>
    public static Task ChangeWhileNobodyConnectsAsync(this DbContext db, Func<Task> change) =>
        db.ChangeHoldingAsync(NobodyConnectsHold(), change);

    /// <summary>Keeps any connection from being made from a code until the open transaction ends, as <see cref="ChangeWhileNobodyConnectsAsync" /> does.</summary>
    public static Task HoldConnectingAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync(NobodyConnectsHold(), cancellationToken);

    /// <summary>As <see cref="ChangeHoldingAsync" />, while nothing else changes the import from Asana.</summary>
    public static Task ChangeHoldingImportAsync(this DbContext db, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT pg_advisory_xact_lock({IMPORT_LOCK_KEY})", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, while nothing else changes the keys to Cloudflare Turnstile.</summary>
    public static Task ChangeHoldingTurnstileAsync(this DbContext db, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT pg_advisory_xact_lock({TURNSTILE_LOCK_KEY})", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, while nothing else changes the connection to Slack, a Slack link, a tie, a Daily check or the organisation's settings.</summary>
    public static Task ChangeHoldingSlackAsync(this DbContext db, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT pg_advisory_xact_lock({SLACK_LOCK_KEY})", change);

    /// <summary>As <see cref="ChangeHoldingAsync" />, while nothing else changes the requests for a password reset link to the normalised <paramref name="email" />.</summary>
    public static Task ChangeHoldingResetRequestsAsync(this DbContext db, string email, Func<Task> change) =>
        db.ChangeHoldingAsync($"SELECT pg_advisory_xact_lock({RESET_REQUEST_LOCK_CLASS}, hashtext({email}))", change);

    /// <summary>Keeps the changes that add dependencies apart until the open transaction ends.</summary>
    public static Task HoldDependenciesAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({DEPENDENCY_LOCK_KEY})", cancellationToken);

    /// <summary>Keeps the changes that nest portfolios apart until the open transaction ends.</summary>
    public static Task HoldPortfolioNestingAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({PORTFOLIO_NESTING_LOCK_KEY})", cancellationToken);

    /// <summary>Keeps the changes that put goals under goals apart until the open transaction ends.</summary>
    public static Task HoldGoalNestingAsync(this DbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({GOAL_NESTING_LOCK_KEY})", cancellationToken);

    /// <summary>Keeps other trades of the provider refresh token with <paramref name="tokenHash" /> waiting until the open transaction ends.</summary>
    public static Task HoldProviderTokenAsync(this DbContext db, string tokenHash, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({PROVIDER_TOKEN_LOCK_CLASS}, hashtext({tokenHash}))", cancellationToken);

    /// <summary>Keeps other sendings of Outside requests from the connection at <paramref name="address" /> waiting until the open transaction ends.</summary>
    public static Task HoldVisitorConnectionAsync(this DbContext db, string address, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({VISITOR_CONNECTION_LOCK_CLASS}, hashtext({address}))", cancellationToken);

    /// <summary>Whether a save failed because a row with the same unique values exists.</summary>
    public static bool IsDuplicate(this DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    /// <summary>The SQL that holds the row of the person with <paramref name="personId" />.</summary>
    public static FormattableString PersonHold(long personId) => $"SELECT 1 FROM people WHERE id = {personId} FOR NO KEY UPDATE";

    private static FormattableString NobodyConnectsHold() => $"SELECT pg_advisory_xact_lock({CLIENT_BLOCK_LOCK_KEY})";

    private static FormattableString TeamHold(long teamId) => $"SELECT 1 FROM teams WHERE id = {teamId} FOR NO KEY UPDATE";

    /// <summary>Whether another save changed a row first, added the one this save adds, removed or newly referred to a row this save refers to or removes, or locked rows this save waits for while waiting for its own.</summary>
    private static bool IsLostRace(Exception exception)
    {
        if (exception is DbUpdateConcurrencyException)
            return true;

        for (Exception? cause = exception; cause is not null; cause = cause.InnerException)
        {
            if (cause is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation or PostgresErrorCodes.DeadlockDetected })
                return true;
        }

        return false;
    }
}
