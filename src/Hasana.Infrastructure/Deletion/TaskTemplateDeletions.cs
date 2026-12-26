using System.Linq.Expressions;
using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.ProjectTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted Task templates.</summary>
internal sealed class TaskTemplateDeletions(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal, IProjectTemplateAccess templates)
    : FilingDeletionsBase<TaskTemplate>(db, changes, removal), IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.TaskTemplate;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await Deleted.AsNoTracking().Select(template => new
        {
            template.Id,
            template.Name,
            Holder = template.ProjectId != null ? DeletedKind.Project : DeletedKind.ProjectTemplate,
            Within = template.ProjectId != null ? template.Project!.Name : template.ProjectTemplate!.Name,
            IsWithinDeleted = template.Project!.DeletedAt != null || template.ProjectTemplate!.DeletedAt != null,
            template.DeletedBy,
            DeletedAt = template.DeletedAt!.Value,
        }).ToListAsync(cancellationToken);
        return rows.Select(row => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt)
        {
            DeletedWithin = row.IsWithinDeleted ? new DeletedContainer(row.Holder, row.Within) : null,
        })).ToList();
    }

    protected override async Task HoldAsync(long id, Func<Task> decide, CancellationToken cancellationToken)
    {
        TaskTemplate? template = await Deleted.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (template?.ProjectId is { } projectId)
            await Changes.ChangeOnProjectAsync(projectId, decide, cancellationToken);
        else if (template?.ProjectTemplateId is { } projectTemplateId)
            await templates.HoldAsync(projectTemplateId, decide, cancellationToken);
    }

    protected override async Task BringBackAsync(TaskTemplate item, CancellationToken cancellationToken)
    {
        bool isHolderStanding = item.ProjectId is { } projectId
            ? await Db.Projects.AnyAsync(project => project.Id == projectId, cancellationToken)
            : await Db.ProjectTemplates.AnyAsync(template => template.Id == item.ProjectTemplateId, cancellationToken);
        if (!isHolderStanding)
            throw new RefusedException(Refusal.DeletedWithin);

        item.Restore();
    }

    protected override Expression<Func<Attachment, bool>> IsFileOf(long id) => file => file.TaskTemplateId == id;
}
