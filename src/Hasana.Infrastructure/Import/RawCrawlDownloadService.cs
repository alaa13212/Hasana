using System.IO.Compression;
using Hasana.Application.Attachments;
using Hasana.Application.Import;
using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Import;

internal sealed class RawCrawlDownloadService(HasanaDbContext db, IAttachmentStorage storage, ICurrentPerson currentPerson) : IRawCrawlDownloadService
{
    public async Task<RawCrawlZip?> OpenAsync(long projectId, CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        string? name = await db.AsanaProjects.Where(project => project.Id == projectId).Select(project => project.Name).SingleOrDefaultAsync(cancellationToken);
        if (name is null)
            return null;

        List<Entry> entries = await db.RawItems.Where(AsanaKinds.IS_ZIPPED).Where(item => item.IsStored && (item.ProjectId == projectId || item.ProjectId == null))
            .OrderBy(item => item.Path).Select(item => new Entry(item.Path, item.StorageKey)).ToListAsync(cancellationToken);
        if (entries.Count == 0)
            return null;

        string disposition = AttachmentName.Clean($"asana-{name}.zip").ToContentDisposition(AttachmentDisplay.Download);
        return new RawCrawlZip(disposition, (output, cancellation) => WriteAsync(entries, output, cancellation));
    }

    private async Task WriteAsync(IReadOnlyList<Entry> entries, Stream output, CancellationToken cancellationToken)
    {
        await using ZipArchive zip = await ZipArchive.CreateAsync(output, ZipArchiveMode.Create, true, null, cancellationToken);
        foreach (Entry entry in entries)
        {
            await using Stream? content = await storage.OpenAsync(entry.StorageKey, cancellationToken);
            if (content is null)
                continue;

            await using Stream target = await zip.CreateEntry(entry.Path, CompressionLevel.Fastest).OpenAsync(cancellationToken);
            await content.CopyToAsync(target, cancellationToken);
        }
    }

    private readonly record struct Entry(string Path, string StorageKey);
}
