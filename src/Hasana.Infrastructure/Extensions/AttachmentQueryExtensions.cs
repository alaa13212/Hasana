using Hasana.Domain.Attachments;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;

namespace Hasana.Infrastructure.Extensions;

internal static class AttachmentQueryExtensions
{
    /// <summary>
    ///     The attachments the person of <paramref name="scope" /> may read: the Key resources of projects they may read, those on tasks
    ///     they may read and those uploaded for a Form, apart from those of a deleted comment and another person's upload for a comment or answers not sent yet.
    /// </summary>
    public static IQueryable<Attachment> ReadableAttachments(this HasanaDbContext db, ReadScope scope)
    {
        long personId = scope.PersonId;
        IQueryable<long> readableTasks = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return db.Attachments.Where(attachment => (attachment.TaskId != null && readableTasks.Contains(attachment.TaskId.Value)
                                                   || attachment.ProjectId != null && readableProjects.Contains(attachment.ProjectId.Value)
                                                   || attachment.Form != null)
                                                  && (attachment.Comment == null || attachment.Comment.DeletedAt == null)
                                                  && (!attachment.IsDraft || attachment.AddedById == personId));
    }
}
