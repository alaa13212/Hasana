// ReSharper disable NotAccessedPositionalProperty.Global -- the service worker reads these, not this code.

using System.Text.Json.Serialization;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Push;

/// <summary>
///     What a device shows for one or more notices or for the reminder of the Daily routine, as the service worker reads it: the message's sentence, how many more notices it stands for with the start of what was
///     written, empty for neither, the path that opens it, the HTML <c>lang</c> and <c>dir</c> of the sentence, and a tag a message sent twice has in common.
/// </summary>
internal sealed record PushMessage(string Title, string Body, string Url, string Lang, string Dir, string Tag)
{
    /// <summary>The most characters of a title.</summary>
    private const int MAX_TITLE_LENGTH = 500;

    private const string ROUTINE_TAG = "daily-routine";

    /// <summary>When the message is of no more use to the person, which the push service is told instead of the device; null for one that always is.</summary>
    [JsonIgnore]
    public DateTimeOffset? EndsAt { get; private init; }

    /// <summary>What a device shows for <paramref name="message" />.</summary>
    public static PushMessage From(NoticeMessage message)
    {
        string?[] body = [message.Text.More, message.Text.Words];
        return new PushMessage(message.Text.Sentence.CutTo(MAX_TITLE_LENGTH), string.Join('\n', body.Where(line => !string.IsNullOrEmpty(line))), message.Path, message.Language.Code, message.Language.HtmlDirection,
            TagOf(message))
        {
            EndsAt = message.EndsAt,
        };
    }

    private static string TagOf(NoticeMessage message) => message.Kind switch
    {
        NoticeMessageKind.DailyRoutine => ROUTINE_TAG,
        NoticeMessageKind.Single => $"inbox-{message.ItemIds[0].ToInvariantString()}",
        _ => $"inbox-count-{message.ItemIds[0].ToInvariantString()}",
    };
}
