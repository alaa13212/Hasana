// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Collections.Frozen;
using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>Who posted a message of a channel and what kind it is, without what it says.</summary>
internal sealed record SlackChannelMessage
{
    /// <summary>Slack's kinds of messages people write besides the plain one, which has no kind.</summary>
    private static readonly FrozenSet<string> KINDS_OF_PEOPLE = new[] { "file_share", "me_message" }.ToFrozenSet();

    /// <summary>Slack's id of the account that posted it; null when it was none.</summary>
    [JsonPropertyName("user")]
    public string? AccountId { get; init; }

    /// <summary>When it was posted, which is its id in the channel too.</summary>
    [JsonPropertyName("ts")]
    public string? Id { get; init; }

    /// <summary>The id of the message that starts its thread; null outside a thread.</summary>
    [JsonPropertyName("thread_ts")]
    public string? ThreadId { get; init; }

    [JsonPropertyName("subtype")]
    public string? Kind { get; init; }

    /// <summary>Slack's id of the bot or app that posted it; null for none.</summary>
    [JsonPropertyName("bot_id")]
    public string? BotId { get; init; }

    /// <summary>Whether somebody wrote it in the channel itself: it is no reply, no line of Slack's own and no bot's or app's.</summary>
    [JsonIgnore]
    public bool IsUpdate => AccountId is not null && BotId is null && (ThreadId is null || ThreadId == Id) && (Kind is null || KINDS_OF_PEOPLE.Contains(Kind));
}
