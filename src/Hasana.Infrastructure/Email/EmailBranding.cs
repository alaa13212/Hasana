using Hasana.Application.Attachments;
using Hasana.Domain.Organisations;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Email;

internal sealed class EmailBranding(HasanaDbContext db, IAttachmentStorage storage, ILogger<EmailBranding> logger) : IEmailBranding
{
    public async Task<EmailBrand> ReadAsync(CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().Include(organisation => organisation.Logo).SingleAsync(cancellationToken);
        return new EmailBrand(organisation.Name, organisation.Colour, await ReadLogoAsync(organisation.Logo?.EmailKey, cancellationToken));
    }

    /// <summary>The logo under <paramref name="key" />; null without one, or when storage cannot give it.</summary>
    private async Task<byte[]?> ReadLogoAsync(string? key, CancellationToken cancellationToken)
    {
        if (key is null)
            return null;

        try
        {
            await using Stream? content = await storage.OpenAsync(key, cancellationToken);
            if (content is null)
                return null;

            using MemoryStream copy = new();
            await content.CopyToAsync(copy, cancellationToken);
            return copy.ToArray();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Email: reading the logo under Key={Key} failed; the email goes without it.", key);
            return null;
        }
    }
}
