using System.Collections.Concurrent;
using Hasana.Application.Email;

namespace Hasana.Server.Apis.Tests;

/// <summary>An SMTP server stand-in that keeps every email it is sent.</summary>
public sealed class Outbox : IEmailSender
{
    /// <summary>The install address links in emails start with.</summary>
    public const string PUBLIC_URL = "https://hasana.example/";

    private readonly List<EmailMessage> _sent = new();
    private readonly ConcurrentDictionary<string, byte> _failingRecipients = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>What sending waits for, given the token that stops it; null to send at once.</summary>
    public Func<CancellationToken, Task>? WhileSending { get; set; }

    /// <summary>What the server waits for before it confirms an email it has delivered, given the token that stops it; null to confirm at once.</summary>
    public Func<CancellationToken, Task>? WhileConfirming { get; set; }

    public bool CanSend => true;

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_sent)
                return _sent.ToList();
        }
    }

    public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (_failingRecipients.ContainsKey(message.To))
            throw new InvalidOperationException("The test SMTP server is unreachable.");

        if (WhileSending is { } wait)
            await wait(cancellationToken);

        lock (_sent)
            _sent.Add(message);

        if (WhileConfirming is { } confirm)
            await confirm(cancellationToken);
    }

    /// <summary>Every email sent to <paramref name="to" />.</summary>
    public IReadOnlyList<EmailMessage> SentTo(string to) =>
        Sent.Where(email => string.Equals(email.To, to, StringComparison.OrdinalIgnoreCase)).ToList();

    /// <summary>Makes sending to <paramref name="to" /> throw until the returned handle is disposed.</summary>
    public IDisposable FailFor(string to)
    {
        _failingRecipients[to] = 0;
        return new FailingRecipient(_failingRecipients, to);
    }

    /// <summary>The secret in the link of the last email sent to <paramref name="to" />.</summary>
    public string LastTokenTo(string to)
    {
        EmailMessage message = Sent.Last(sent => string.Equals(sent.To, to, StringComparison.OrdinalIgnoreCase));
        string link = message.Body.ReplaceLineEndings("\n").Split('\n').Single(line => line.StartsWith(PUBLIC_URL, StringComparison.Ordinal));
        return Uri.UnescapeDataString(link[(link.LastIndexOf('/') + 1)..]);
    }

    private sealed class FailingRecipient(ConcurrentDictionary<string, byte> recipients, string address) : IDisposable
    {
        public void Dispose() => recipients.TryRemove(address, out _);
    }
}
