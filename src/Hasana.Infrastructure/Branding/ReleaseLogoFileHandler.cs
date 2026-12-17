using Hasana.Application.Attachments;
using Hasana.Application.Jobs;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Branding;

/// <summary>Drops the file of a logo upload that was interrupted or refused before its logo was saved.</summary>
internal sealed class ReleaseLogoFileHandler(HasanaDbContext db, IAttachmentStorage storage) : IJobHandler<ReleaseLogoFile>
{
    public async Task HandleAsync(ReleaseLogoFile job, CancellationToken cancellationToken)
    {
        if (!await db.BrandLogos.AnyAsync(logo => logo.Key == job.Key || logo.EmailKey == job.Key || logo.FaviconKey == job.Key || logo.HomeIconKey == job.Key, cancellationToken))
            await storage.DeleteAsync(job.Key, cancellationToken);
    }
}
