namespace Hasana.Application.Email;

/// <summary>An email to one person: its plain text, and the same as HTML with the picture it shows.</summary>
public sealed record EmailMessage(string To, string Subject, string Body)
{
    /// <summary>The content id <see cref="Html" /> shows <see cref="Logo" /> by.</summary>
    public const string LOGO_CONTENT_ID = "logo";

    /// <summary>The name shown as the sender's beside the install's address; null for the address alone.</summary>
    public string? SenderName { get; init; }

    public string? Html { get; init; }

    /// <summary>A PNG that travels inside the email; null for none.</summary>
    public byte[]? Logo { get; init; }
}
