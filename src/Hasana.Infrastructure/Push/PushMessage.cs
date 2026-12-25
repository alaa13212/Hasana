// ReSharper disable NotAccessedPositionalProperty.Global -- the service worker reads these, not this code.

using Hasana.Application.Inbox;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Push;

/// <summary>
///     What a device shows for one or more notices, as the service worker reads it: the message's sentence, how many more notices it stands for with the start of what was
///     written, empty for neither, the path that opens it in the Inbox, the HTML <c>lang</c> and <c>dir</c> of the sentence, and a tag a message sent twice has in common.
/// </summary>
internal sealed record PushMessage(string Title, string Body, string Url, string Lang, string Dir, string Tag)
{
    /// <summary>The most characters of a title.</summary>
    private const int MAX_TITLE_LENGTH = 500;

    /// <summary>What a device shows for <paramref name="message" />.</summary>
    public static PushMessage From(NoticeMessage message)
    {
        string firstId = message.ItemIds[0].ToInvariantString();
        string?[] body = [message.Text.More, message.Text.Words];
        return new PushMessage(message.Text.Sentence.CutTo(MAX_TITLE_LENGTH), string.Join('\n', body.Where(line => !string.IsNullOrEmpty(line))), PathOf(message), message.Language.Code, message.Language.HtmlDirection,
            message.Kind == NoticeMessageKind.Single ? $"inbox-{firstId}" : $"inbox-count-{firstId}");
    }

    private static string PathOf(NoticeMessage message) => message.Kind switch
    {
        NoticeMessageKind.Single => InboxLink.PathOfMessage(message.ItemIds),
        NoticeMessageKind.InboxGroup => InboxLink.PathOfGroup(message.ItemIds),
        NoticeMessageKind.MovedDueDates => InboxLink.PathOf(InboxView.All),
        _ => throw new ArgumentOutOfRangeException(nameof(message)),
    };
}
