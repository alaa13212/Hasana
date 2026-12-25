using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>The name and email someone without an account gives with their answers to a Public form, asked for as its editor chose. Nothing checks that they are theirs.</summary>
public sealed class SenderContact(ContactAsk nameAsk, ContactAsk emailAsk)
{
    /// <summary>How the name is asked for.</summary>
    public ContactAsk NameAsk { get; } = nameAsk;

    /// <summary>How the email is asked for.</summary>
    public ContactAsk EmailAsk { get; } = emailAsk;

    [ValidDisplayName(Refusal.MissingName, When = nameof(IsNameChecked))]
    public string Name { get; set; } = string.Empty;

    [ValidEmail(Refusal.InvalidEmail, When = nameof(IsEmailChecked))]
    public string Email { get; set; } = string.Empty;

    /// <summary>Whether the name must be one: it is required or given.</summary>
    public bool IsNameChecked => IsChecked(NameAsk, Name);

    /// <summary>Whether the email must look like one: it is required or given.</summary>
    public bool IsEmailChecked => IsChecked(EmailAsk, Email);

    /// <summary>Takes the name and email <paramref name="sent" />, null for none, less what is not asked for.</summary>
    public void Take(SentContact? sent)
    {
        Name = Asked(NameAsk, sent?.Name);
        Email = Asked(EmailAsk, sent?.Email);
    }

    /// <summary>The name and email, to be sent.</summary>
    public SentContact ToSent() => new(Name, Email);

    private static string Asked(ContactAsk ask, string? given) => ask == ContactAsk.NotAsked || given is null ? string.Empty : given.Trim();

    private static bool IsChecked(ContactAsk ask, string answer) => ask == ContactAsk.Required || (ask == ContactAsk.Optional && !string.IsNullOrWhiteSpace(answer));
}
