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
        string[] body = [message.More, message.Words];
        string firstId = message.ItemIds[0].ToInvariantString();
        return new PushMessage(message.Sentence.CutTo(MAX_TITLE_LENGTH), string.Join('\n', body.Where(line => line.Length > 0)), PathOf(message), message.Language.Code, message.Language.HtmlDirection,
            message.IsCount ? $"inbox-count-{firstId}" : $"inbox-{firstId}");
    }

    private static string PathOf(NoticeMessage message) => message switch
    {
        { IsInboxGroup: true } => InboxLink.PathOfGroup(message.ItemIds[0]),
        { IsCount: true } => InboxLink.PathOf(InboxView.All),
        _ => InboxLink.PathOfMessage(message.ItemIds),
    };
}
