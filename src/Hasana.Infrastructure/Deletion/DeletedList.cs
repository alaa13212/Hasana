using Hasana.Application.Deletion;
using Hasana.Application.People;
using Hasana.Domain.Deletion;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

internal sealed class DeletedList(HasanaDbContext db) : IDeletedList
{
    private const int EXCERPT_LENGTH = 80;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        List<DeletedItem> items = new();
        items.AddRange(await ReadTasksAsync(cancellationToken));
        items.AddRange(await ReadProjectsAsync(cancellationToken));
        items.AddRange(await ReadAttachmentsAsync(cancellationToken));
        items.AddRange(await ReadCommentsAsync(cancellationToken));
        return items.OrderByDescending(item => item.DeletedAt).ThenBy(item => item.Kind).ThenBy(item => item.Id).ToList();
    }

    private async Task<List<DeletedItem>> ReadTasksAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Tasks.IgnoreQueryFilters().AsNoTracking()
            .Where(task => task.DeletedAt != null && task.DeletedWithTaskId == null && task.DeletedWithProjectId == null)
            .Select(task => new
            {
                task.Id,
                task.Name,
                Within = task.Parent != null ? task.Parent.Name : task.Project.Name,
                IsWithinDeleted = (task.Parent != null && task.Parent.DeletedAt != null) || task.Project.DeletedAt != null,
                task.DeletedBy,
                DeletedAt = task.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new DeletedItem(DeletedKind.Task, row.Id, row.Name, row.Within, PersonSummary.From(row.DeletedBy!), row.DeletedAt, DeletionRetention.PurgeAt(row.DeletedAt), row.IsWithinDeleted)).ToList();
    }

    private async Task<List<DeletedItem>> ReadProjectsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Projects.IgnoreQueryFilters().AsNoTracking()
            .Where(project => project.DeletedAt != null)
            .Select(project => new { project.Id, project.Name, Within = project.Team.Name, project.DeletedBy, DeletedAt = project.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new DeletedItem(DeletedKind.Project, row.Id, row.Name, row.Within, PersonSummary.From(row.DeletedBy!), row.DeletedAt, DeletionRetention.PurgeAt(row.DeletedAt), false)).ToList();
    }

    private async Task<List<DeletedItem>> ReadAttachmentsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Attachments.IgnoreQueryFilters().AsNoTracking()
            .Where(attachment => attachment.DeletedAt != null)
            .Select(attachment => new
            {
                attachment.Id,
                attachment.Name,
                Within = attachment.Task.Name,
                IsWithinDeleted = attachment.Task.DeletedAt != null || attachment.Task.Project.DeletedAt != null || (attachment.Comment != null && attachment.Comment.DeletedAt != null),
                attachment.DeletedBy,
                DeletedAt = attachment.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new DeletedItem(DeletedKind.Attachment, row.Id, row.Name, row.Within, PersonSummary.From(row.DeletedBy!), row.DeletedAt, DeletionRetention.PurgeAt(row.DeletedAt), row.IsWithinDeleted)).ToList();
    }

    private async Task<List<DeletedItem>> ReadCommentsAsync(CancellationToken cancellationToken)
    {
        var rows = await db.Comments.AsNoTracking()
            .Where(comment => comment.DeletedAt != null)
            .Select(comment => new
            {
                comment.Id,
                Body = comment.Body.Length > EXCERPT_LENGTH ? comment.Body.Substring(0, EXCERPT_LENGTH) : comment.Body,
                Within = comment.Task.Name,
                IsWithinDeleted = comment.Task.DeletedAt != null || comment.Task.Project.DeletedAt != null,
                comment.DeletedBy,
                DeletedAt = comment.DeletedAt!.Value,
            })
            .ToListAsync(cancellationToken);
        return rows.Select(row => new DeletedItem(DeletedKind.Comment, row.Id, row.Body, row.Within, PersonSummary.From(row.DeletedBy!), row.DeletedAt, DeletionRetention.PurgeAt(row.DeletedAt), row.IsWithinDeleted)).ToList();
    }
}
