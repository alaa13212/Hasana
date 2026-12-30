using Hasana.Domain.DailyChecks;
using Hasana.Domain.Slack;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Slack;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.DailyChecks;

internal sealed class DailyCheckLooks(HasanaDbContext db, ISlackTokens tokens, ISlackClient client, ISlackFailures failures) : IDailyCheckLooks
{
    public async Task LookAsync(long checkId, CancellationToken cancellationToken)
    {
        DailyCheck? check = await db.DailyChecks.AsNoTracking().SingleOrDefaultAsync(item => item.Id == checkId, cancellationToken);
        SlackConnection? connection = await db.SlackConnections.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (check is null || connection is not { HasDailyChecks: true, Problem: null } || await tokens.OpenAsync(connection, cancellationToken) is not { } token)
            return;

        Task<SlackReply<SlackTokenAnswer>> asksToken = client.AskAboutTokenAsync(token, cancellationToken);
        Task<SlackReply<SlackChannelAnswer>> asksChannel = client.ReadChannelAsync(token, check.ChannelId, cancellationToken);
        await Task.WhenAll(asksToken, asksChannel);
        (SlackReply<SlackTokenAnswer> aboutToken, SlackReply<SlackChannelAnswer> aboutChannel) = (await asksToken, await asksChannel);
        if (new[] { aboutToken.Answer?.Error, aboutChannel.Answer?.Error }.OfType<string>().Select(SlackErrors.FindTokenProblem).FirstOrDefault(problem => problem is not null) is { } refused)
        {
            await failures.StopAsync(connection, refused, cancellationToken);
            return;
        }

        if (DailyCheckLook.From(aboutToken, aboutChannel) is { } look)
            await NoteAsync(new Asked(check, connection), look, cancellationToken);
    }

    /// <summary>Notes what <paramref name="look" /> found of the check in <paramref name="asked" />, unless its report was settled or the connection changed since.</summary>
    private Task NoteAsync(Asked asked, DailyCheckLook look, CancellationToken cancellationToken) => db.ChangeHoldingSlackAsync(async () =>
    {
        if (await db.DailyChecks.SingleOrDefaultAsync(item => item.Id == asked.Check.Id, cancellationToken) is not { } check || check.SettledOn != asked.Check.SettledOn
            || !await db.SlackConnections.AnyAsync(current => current.EncryptedToken == asked.Connection.EncryptedToken, cancellationToken))
            return;

        if (look.Problem is null && check.Problem is { } known && !look.ShowsEndOf(known))
            return;

        check.NoteLook(look.Problem);
        await db.SaveChangesAsync(cancellationToken);
    });

    /// <summary>The check Slack was asked about and the connection it was asked through, as they stood then.</summary>
    private readonly record struct Asked(DailyCheck Check, SlackConnection Connection);
}
