using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class AttachmentQueryExtensions
{
    /// <summary>
    ///     The attachments the person of <paramref name="scope" /> may read: the Key resources of projects they may read, those on tasks
    ///     they may read, those of the Task templates of projects and project templates they may read, the Text pictures of goals and project templates they may read, those of Forms that take answers and, but for an agent, of the other Forms they may change, those uploaded for a Form and, but for an agent, those on their own Private notes, apart from those of a deleted comment and another person's
    ///     upload for a comment, review request, answers or a template not saved yet.
    /// </summary>
    public static IQueryable<Attachment> ReadableAttachments(this HasanaDbContext db, ReadScope scope)
    {
        long personId = scope.PersonId;
        bool isAgent = scope.IsAgent;
        IQueryable<TaskItem> readableTasks = db.Tasks.Where(scope.Tasks);
        IQueryable<long> readableProjects = db.Projects.Where(scope.Projects).Select(project => project.Id);
        IQueryable<long> readableTemplates = db.ProjectTemplates.Where(scope.ProjectTemplates).Select(template => template.Id);
        IQueryable<long> readableGoals = db.Goals.Where(scope.Goals).Select(goal => goal.Id);
        IQueryable<long> answeredForms = db.Forms.Where(Form.TAKING_ANSWERS).Select(form => form.Id);
        IQueryable<long> dispatchedForms = db.Forms.Where(scope.DispatchedForms).Select(form => form.Id);
        return db.Attachments.Where(attachment => (attachment.TaskId != null && readableTasks.Any(task => task.Id == attachment.TaskId)
                                                   || attachment.ProjectId != null && readableProjects.Contains(attachment.ProjectId.Value)
                                                   || attachment.TaskTemplate != null && attachment.TaskTemplate.ProjectId != null && readableProjects.Contains(attachment.TaskTemplate.ProjectId.Value)
                                                   || attachment.TaskTemplate != null && attachment.TaskTemplate.ProjectTemplateId != null && readableTemplates.Contains(attachment.TaskTemplate.ProjectTemplateId.Value)
                                                   || attachment.GoalId != null && readableGoals.Contains(attachment.GoalId.Value)
                                                   || attachment.ProjectTemplateId != null && readableTemplates.Contains(attachment.ProjectTemplateId.Value)
                                                   || attachment.Form != null && (!attachment.IsTextPicture || attachment.LeftTextAt == null && answeredForms.Contains(attachment.FormId!.Value) || !isAgent && dispatchedForms.Contains(attachment.FormId!.Value))
                                                   || !isAgent && attachment.PrivateNote != null && attachment.PrivateNote.PersonId == personId)
                                                  && (attachment.Comment == null || attachment.Comment.DeletedAt == null)
                                                  && (!attachment.IsDraft || attachment.AddedById == personId));
    }

    /// <summary>The files with <paramref name="ids" /> that the person of <paramref name="holder" /> uploaded for something of its task they had not sent yet, waiting no longer; refuses when one is missing.</summary>
    public static async Task<List<Attachment>> TakeUnsentAsync(this HasanaDbContext db, UnsentFileHolder holder, IEnumerable<long> ids, CancellationToken cancellationToken)
    {
        long[] wanted = ids.Distinct().ToArray();
        if (wanted.Length == 0)
            return [];

        List<Attachment> uploads = await db.Attachments
            .Where(upload => wanted.Contains(upload.Id) && upload.IsDraft && upload.TaskId == holder.TaskId && upload.AddedById == holder.PersonId)
            .ToListAsync(cancellationToken);
        if (uploads.Count != wanted.Length)
            throw new RefusedException(Refusal.UnknownAttachment);

        foreach (Attachment upload in uploads)
            (upload.IsDraft, upload.DraftId) = (false, null);

        return uploads;
    }

    /// <summary>Those of <paramref name="attachments" /> that are on a task and not on a comment or round of it.</summary>
    public static IQueryable<Attachment> OnTasksThemselves(this IQueryable<Attachment> attachments) => attachments.Where(attachment =>
        attachment.TaskId != null && attachment.CommentId == null && attachment.ReviewRoundId == null && attachment.DecisionRoundId == null && !attachment.IsDraft);

    /// <summary>Those of <paramref name="attachments" /> that are on a task that is not Deleted, on a comment of it only while that is not Deleted either.</summary>
    public static IQueryable<Attachment> OnStandingTasks(this IQueryable<Attachment> attachments, HasanaDbContext db) => attachments.Where(attachment =>
        db.Tasks.Any(task => task.Id == attachment.TaskId) && (attachment.Comment == null || attachment.Comment.DeletedAt == null));

    /// <summary>The attachment with <paramref name="attachmentId" /> when the person of <paramref name="scope" /> may open its content now: a file they may read that is stored and ready.</summary>
    public static Task<Attachment?> FindOpenableFileAsync(this HasanaDbContext db, ReadScope scope, long attachmentId, CancellationToken cancellationToken) =>
        db.ReadableAttachments(scope).AsNoTracking()
            .SingleOrDefaultAsync(attachment => attachment.Id == attachmentId && attachment.StorageKey != null && attachment.Scan == ScanState.Ready, cancellationToken);
}

/// <summary>Whose unsent files, and for what task.</summary>
internal readonly record struct UnsentFileHolder(long TaskId, long? PersonId);
