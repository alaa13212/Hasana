using Hasana.Domain.Attachments;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Extensions;

internal static class NoticeProducerExtensions
{
    /// <summary>Tells of each of <paramref name="files" /> found infected, as <see cref="INoticeProducer.ProduceFileInfectedAsync" /> does.</summary>
    public static async Task ProduceFilesInfectedAsync(this INoticeProducer notices, IEnumerable<Attachment> files, CancellationToken cancellationToken)
    {
        foreach (Attachment infected in files.Where(file => file.Scan == ScanState.Infected))
            await notices.ProduceFileInfectedAsync(infected, cancellationToken);
    }
}
