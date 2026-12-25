using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Who reads Inbox items, and what is worded for them without its name, as in a message that leaves Hasana.</summary>
internal readonly record struct InboxReading(ReadScope Scope, PrivateNames Hidden)
{
    /// <summary>The reading of the Inbox itself, which hides nothing the reader may read.</summary>
    public static InboxReading OfInbox(ReadScope scope) => new(scope, PrivateNames.NONE);
}
