using Hasana.Application.Email;

namespace Hasana.Server.Apis.Tests;

/// <summary>An SMTP server stand-in that keeps every email it is sent.</summary>
public sealed class Outbox : IEmailSender
{
    /// <summary>The install address links in emails start with.</summary>
    public const string PUBLIC_URL = "https://hasana.example/";

    private readonly List<EmailMessage> _sent = new();

    /// <summary>Whether sending throws, as an unreachable SMTP server does.</summary>
    public bool ShouldFail { get; set; }

    public bool CanSend => true;

    public IReadOnlyList<EmailMessage> Sent
    {
        get
        {
            lock (_sent)
                return _sent.ToList();
        }
    }

    public Task SendAsync(EmailMessage message, CancellationToken cancellationToken)
    {
        if (ShouldFail)
            throw new InvalidOperationException("The test SMTP server is unreachable.");

        lock (_sent)
            _sent.Add(message);

        return Task.CompletedTask;
    }

    /// <summary>The secret in the link of the last email sent to <paramref name="to" />.</summary>
    public string LastTokenTo(string to)
    {
        EmailMessage message = Sent.Last(sent => sent.To == to);
        string link = message.Body.ReplaceLineEndings("\n").Split('\n').Single(line => line.StartsWith(PUBLIC_URL, StringComparison.Ordinal));
        return Uri.UnescapeDataString(link[(link.LastIndexOf('/') + 1)..]);
    }
}
