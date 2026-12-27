using System.Net.Mail;

namespace Hasana.Domain.People;

/// <summary>The rules for the email a person signs in with.</summary>
public static class EmailAddress
{
    public const int MAX_LENGTH = 320;

    /// <summary>The form an email is checked, stored and looked up in: trimmed and in lower case.</summary>
    public static string Normalise(string email) => email.Trim().ToLowerInvariant();

    /// <summary>Whether <paramref name="email" />, normalised, is one bare address such as huda@example.com, with no control character.</summary>
    public static bool IsValid(string email)
    {
        string normalised = Normalise(email);
        return normalised.Length <= MAX_LENGTH &&
               !normalised.Any(char.IsControl) &&
               MailAddress.TryCreate(normalised, out MailAddress? address) &&
               address.Address == normalised;
    }
}
