// ReSharper disable NotAccessedPositionalProperty.Global -- the service worker reads these, not this code.

namespace Hasana.Infrastructure.Push;

/// <summary>
///     What a device shows for a notice, as the service worker reads it: the notice's sentence, the start of what was written, empty for none, the path that opens its Inbox
///     item, the HTML <c>lang</c> and <c>dir</c> of the sentence, and a tag a message sent twice has in common.
/// </summary>
internal sealed record PushMessage(string Title, string Body, string Url, string Lang, string Dir, string Tag);
