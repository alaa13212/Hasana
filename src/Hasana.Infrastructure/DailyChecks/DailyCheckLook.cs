using Hasana.Application.DailyChecks;
using Hasana.Domain.DailyChecks;
using Hasana.Infrastructure.Slack;

namespace Hasana.Infrastructure.DailyChecks;

/// <summary>What Slack said when asked whether a Daily check could post: the <paramref name="Problem" /> found, null for none, and whether it said who may post in the channel.</summary>
internal sealed record DailyCheckLook(DailyCheckProblem? Problem, bool IsPostingKnown = true)
{
    /// <summary>Whether the look shows that <paramref name="problem" /> is over.</summary>
    public bool ShowsEndOf(DailyCheckProblem problem) => Problem is null && problem switch
    {
        DailyCheckProblem.Refused => false,
        DailyCheckProblem.PostingRestricted => IsPostingKnown,
        _ => true,
    };

    /// <summary>What the answers about the token and the channel say, neither of which refuses the token; null when they do not say enough.</summary>
    public static DailyCheckLook? From(SlackReply<SlackTokenAnswer> token, SlackReply<SlackChannelAnswer> channel)
    {
        if (token.Permissions is { } granted && SlackPermissions.FOR_REPORTS.Except(granted).Any())
            return new DailyCheckLook(DailyCheckProblem.PermissionMissing);
        if (channel.Answer?.Error is { } error)
            return new DailyCheckLook(DailyCheckProblems.Of(error));

        return channel.Answer?.Channel switch
        {
            null => null,
            { IsArchived: true } => new DailyCheckLook(DailyCheckProblem.ChannelArchived),
            { HasApp: false } => new DailyCheckLook(DailyCheckProblem.AppNotInChannel),
            { IsReadOnly: true } or { IsThreadOnly: true } => new DailyCheckLook(DailyCheckProblem.PostingRestricted),
            { } found => token.Permissions is null ? null : new DailyCheckLook(null, found.IsReadOnly is not null),
        };
    }
}
