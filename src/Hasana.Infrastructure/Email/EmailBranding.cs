using Hasana.Application.Attachments;
using Hasana.Application.Branding;
using Hasana.Domain.Extensions;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Email;

internal sealed class EmailBranding(HasanaDbContext db, IAttachmentStorage storage, ILogger<EmailBranding> logger) : IEmailBranding
{
    /// <summary>The longest an email waits for storage to give the logo.</summary>
    private static readonly TimeSpan LOGO_WAIT = TimeSpan.FromSeconds(3);

    public async Task<EmailBrand> ReadAsync(CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().Include(organisation => organisation.Logo).SingleAsync(cancellationToken);
        return new EmailBrand(organisation.Name, organisation.Colour, await ReadLogoAsync(organisation.Logo?.EmailKey, cancellationToken));
    }

    /// <summary>The logo under <paramref name="key" />; null without one, or when storage cannot give it in time.</summary>
    private async Task<byte[]?> ReadLogoAsync(string? key, CancellationToken cancellationToken)
    {
        if (key is null)
            return null;

        try
        {
            using CancellationTokenSource wait = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            wait.CancelAfter(LOGO_WAIT);
            CancellationToken token = wait.Token;
            return await Task.Run(() => ReadStoredAsync(key, token), token).WaitAsync(token);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            logger.LogError(exception, "Email: reading the logo under Key={Key} failed or took too long; the email goes without it.", key);
            return null;
        }
    }

    private async Task<byte[]?> ReadStoredAsync(string key, CancellationToken cancellationToken)
    {
        await using Stream? content = await storage.OpenAsync(key, cancellationToken);
        return content is null ? null : await content.ReadWithinAsync(LogoUpload.SIZE_LIMIT, cancellationToken);
    }
}
