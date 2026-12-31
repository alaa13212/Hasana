// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>A page of the messages of a channel.</summary>
internal sealed record SlackMessagesAnswer : SlackPageAnswerBase<SlackChannelMessage>
{
    [JsonPropertyName("messages")]
    public IReadOnlyList<SlackChannelMessage> Messages { get; init; } = [];

    public override IReadOnlyList<SlackChannelMessage> Items => Messages;
}
