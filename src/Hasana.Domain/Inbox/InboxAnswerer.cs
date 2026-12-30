namespace Hasana.Domain.Inbox;

/// <summary>Whose answer an Inbox item waits for.</summary>
public enum InboxAnswerer
{
    /// <summary>Nobody's; what the item is about may still be dealt with, such as a broken Rule that works again.</summary>
    Nobody,

    /// <summary>The reader's own.</summary>
    Reader,

    /// <summary>That of a team the reader triages and routes for.</summary>
    Team,

    /// <summary>That of somebody else, such as whoever the reader asked.</summary>
    Others,
}
