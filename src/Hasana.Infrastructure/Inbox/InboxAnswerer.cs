namespace Hasana.Infrastructure.Inbox;

/// <summary>Whose answer an Inbox item waits for.</summary>
internal enum InboxAnswerer
{
    /// <summary>Nobody's: it tells of an answer.</summary>
    Nobody,

    /// <summary>The reader's own.</summary>
    Reader,

    /// <summary>That of a team the reader triages and routes for.</summary>
    Team,

    /// <summary>That of whoever the reader asked.</summary>
    Others,
}
