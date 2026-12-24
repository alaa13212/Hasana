namespace Hasana.Server.Client.Browser;

/// <summary>Why a person writes Rich text as Markdown in the plain text box instead of the formatted editor.</summary>
public enum PlainTextReason
{
    /// <summary>The editor's script did not load.</summary>
    Unavailable,

    /// <summary>The text holds something the editor would leave out of it.</summary>
    WouldLoseText,
}
