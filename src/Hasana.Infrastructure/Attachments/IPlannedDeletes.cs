using Hasana.Application.Attachments;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Deletes at once stored files that a <see cref="ReleaseAttachmentContent" /> job is planned for.</summary>
internal interface IPlannedDeletes
{
    /// <summary>Deletes what is stored under <paramref name="keys" />, logging a failure to do so. Once the storage does not answer in time, it leaves the rest to their jobs.</summary>
    Task DeleteAsync(IEnumerable<string> keys);
}
