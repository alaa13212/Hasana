using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Slack;

/// <summary>What was read from Slack; without it, the code Slack refused with or the trouble that kept it from answering.</summary>
internal sealed record SlackFinding<T>(T? Found, string? Error = null, SendingTrouble? Trouble = null)
    where T : class
{
    /// <summary>What <paramref name="reply" /> brought instead of what was asked for.</summary>
    public static SlackFinding<T> Without<TAnswer>(SlackReply<TAnswer> reply) where TAnswer : SlackAnswer => new(null, reply.Answer?.Error, reply.Trouble);
}
