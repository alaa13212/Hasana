using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Email;

/// <summary>The install configuration for outgoing email, such as <c>Hasana__Email__SmtpHost</c>; email is off without a host.</summary>
internal sealed class EmailSettings
{
    private const string SECTION = "Hasana:Email";
    private const int DEFAULT_SMTP_PORT = 587;

    /// <summary>The SMTP server's host name; null when the install sends no email.</summary>
    public string? SmtpHost { get; private init; }

    public int SmtpPort { get; private init; } = DEFAULT_SMTP_PORT;

    /// <summary>Whether the connection to the SMTP server is encrypted with STARTTLS or TLS.</summary>
    public bool ShouldUseTls { get; private init; } = true;

    public string? SmtpUsername { get; private init; }

    public string? SmtpPassword { get; private init; }

    /// <summary>The address emails come from, such as hasana@example.com.</summary>
    public string? From { get; private init; }

    /// <summary>The address people open Hasana at, which links in emails start with, such as https://hasana.example.com/.</summary>
    public Uri? PublicUrl { get; private init; }

    public bool CanSend => !string.IsNullOrWhiteSpace(SmtpHost);

    /// <summary>The email settings in <paramref name="configuration" />; refuses settings that turn email on without its sender or public address.</summary>
    public static EmailSettings Read(IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(SECTION);
        EmailSettings settings = new()
        {
            SmtpHost = section[nameof(SmtpHost)],
            SmtpPort = section.GetValue(nameof(SmtpPort), DEFAULT_SMTP_PORT),
            ShouldUseTls = section.GetValue(nameof(ShouldUseTls), true),
            SmtpUsername = section[nameof(SmtpUsername)],
            SmtpPassword = section[nameof(SmtpPassword)],
            From = section[nameof(From)],
            PublicUrl = section.GetValue<Uri?>(nameof(PublicUrl)),
        };
        if (settings.CanSend && (string.IsNullOrWhiteSpace(settings.From) || settings.PublicUrl is not { IsAbsoluteUri: true }))
            throw new InvalidOperationException("Set Hasana__Email__From and an absolute Hasana__Email__PublicUrl when Hasana__Email__SmtpHost is set.");

        return settings;
    }
}
