using Hasana.Application.AccessRequests;

namespace Hasana.Application.Inbox;

/// <summary>
///     What is read beside an Inbox item to list it: its <c>Text</c> in the page's language, else the recipient's saved one, the <c>PageProjectId</c> of the project whose page shows its task
///     to the recipient, if any, and where the <c>AccessRequest</c> it is about stands, if any.
/// </summary>
public readonly record struct InboxItemReadout(string Text, long? PageProjectId, AccessRequestView? AccessRequest = null);
