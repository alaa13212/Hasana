using Hasana.Domain.Inbox;
using Hasana.Domain.People;

namespace Hasana.Application.Inbox;

/// <summary>A notice as one person gets it, with the Inbox item that records it, which is saved with the change that produced the notice.</summary>
public sealed record DeliveredNotice(Notice Notice, Person Recipient, InboxItem Item);
