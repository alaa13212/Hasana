using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Slack;

/// <summary>What came of a request to Slack: its <paramref name="Answer" />, or the <paramref name="Trouble" /> that kept it from giving one.</summary>
internal sealed record SlackReply<TAnswer>(TAnswer? Answer, SendingTrouble? Trouble = null)
    where TAnswer : SlackAnswer
{
    /// <summary>The permissions Slack says the token has; null when it does not say.</summary>
    public IReadOnlyList<string>? Permissions { get; init; }
}
