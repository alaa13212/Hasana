using Hasana.Application.Refusals;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class DailyCheckConnection(HasanaDbContext db, ISlackTokens tokens, ISlackFailures failures) : IDailyCheckConnection
{
    public async Task<SlackConnection> GetConnectionAsync(CancellationToken cancellationToken)
    {
        SlackConnection connection = await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.SlackNotConnected);
        return connection.Problem is null ? connection : throw new RefusedException(Refusal.SlackNotWorking);
    }

    public async Task<SlackConnection> GetOnConnectionAsync(CancellationToken cancellationToken)
    {
        SlackConnection connection = await GetConnectionAsync(cancellationToken);
        return connection.HasDailyChecks ? connection : throw new RefusedException(Refusal.DailyChecksOff);
    }

    public async Task<string> OpenTokenAsync(SlackConnection connection, CancellationToken cancellationToken) =>
        await tokens.OpenAsync(connection, cancellationToken) ?? throw new RefusedException(Refusal.SlackNotWorking);

    public async Task<RefusedException> RefusalOfAsync(SlackConnection connection, string? error, CancellationToken cancellationToken)
    {
        if (error is null)
            return new RefusedException(Refusal.SlackUnreachable);
        if (SlackErrors.OF_PERMISSION.Contains(error))
            return new RefusedException(Refusal.SlackPermissionMissing);
        if (SlackErrors.OF_CHANNEL.ContainsKey(error))
            return new RefusedException(Refusal.UnknownSlackChannel);
        if (error == SlackErrors.NO_ACCOUNT)
            return new RefusedException(Refusal.UnknownSlackAccount);
        if (SlackErrors.FindTokenProblem(error) is not { } problem)
            return new RefusedException(Refusal.SlackRequestRefused);

        await failures.StopAsync(connection, problem, cancellationToken);
        return new RefusedException(Refusal.SlackNotWorking);
    }
}
