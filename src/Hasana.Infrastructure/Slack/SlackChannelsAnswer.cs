// ReSharper disable UnusedAutoPropertyAccessor.Global -- the answer of Slack sets these, not this code.

using System.Text.Json.Serialization;

namespace Hasana.Infrastructure.Slack;

/// <summary>A page of the channels Slack shows the app.</summary>
internal sealed record SlackChannelsAnswer : SlackPageAnswerBase<FoundSlackChannel>
{
    [JsonPropertyName("channels")]
    public IReadOnlyList<FoundSlackChannel> Channels { get; init; } = [];

    public override IReadOnlyList<FoundSlackChannel> Items => Channels;
}
