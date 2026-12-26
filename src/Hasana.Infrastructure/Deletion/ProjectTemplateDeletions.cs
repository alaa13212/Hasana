using System.Linq.Expressions;
using Hasana.Application.Deletion;
using Hasana.Domain.Attachments;
using Hasana.Domain.ProjectTemplates;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.ProjectTemplates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted project templates.</summary>
internal sealed class ProjectTemplateDeletions(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal, IProjectTemplateAccess templates)
    : FilingDeletionsBase<ProjectTemplate>(db, changes, removal), IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.ProjectTemplate;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await Deleted.AsNoTracking()
            .Select(template => new { template.Id, template.Name, Within = template.Team.Name, template.DeletedBy, DeletedAt = template.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        return rows.Select(row => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt))).ToList();
    }

    protected override Task HoldAsync(long id, Func<Task> decide, CancellationToken cancellationToken) => templates.HoldAsync(id, decide, cancellationToken);

    protected override Task BringBackAsync(ProjectTemplate item, CancellationToken cancellationToken)
    {
        item.Restore();
        return Task.CompletedTask;
    }

    protected override Expression<Func<Attachment, bool>> IsFileOf(long id) => file => file.ProjectTemplateId == id || file.TaskTemplate!.ProjectTemplateId == id;
}
