namespace Hasana.Infrastructure.Email;

/// <summary>Reads the organisation branding emails carry.</summary>
internal interface IEmailBranding
{
    Task<EmailBrand> ReadAsync(CancellationToken cancellationToken);
}
