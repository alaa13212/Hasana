using Hasana.Domain.Attachments;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class AttachmentQueryExtensions
{
    /// <summary>
    ///     The attachments the person of <paramref name="scope" /> may read: those on tasks they may read, apart from those of a deleted
    ///     comment and another person's upload for a comment not posted yet.
    /// </summary>
    public static IQueryable<Attachment> ReadableAttachments(this HasanaDbContext db, ReadScope scope)
    {
        long personId = scope.PersonId;
        IQueryable<long> readableTasks = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        return db.Attachments.Where(attachment => readableTasks.Contains(attachment.TaskId)
                                                  && (attachment.Comment == null || attachment.Comment.DeletedAt == null)
                                                  && (!attachment.IsDraft || attachment.AddedById == personId));
    }
}
