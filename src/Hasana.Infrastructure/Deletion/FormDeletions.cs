using System.Linq.Expressions;
using Hasana.Application.Deletion;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Forms;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Rules;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Deletion;

/// <summary>What the deleted list, restoring and purging do for deleted Forms.</summary>
internal sealed class FormDeletions(HasanaDbContext db, IWorkChanges changes, ITaskRemoval removal, IProjectActivityLog activity, IRuleChecks rules, IRuleGoneNames ruleNames)
    : FilingDeletionsBase<Form>(db, changes, removal), IDeletedKindHandler
{
    public DeletedKind Kind => DeletedKind.Form;

    public async Task<IReadOnlyList<DeletedItem>> ReadAsync(CancellationToken cancellationToken)
    {
        var rows = await Deleted.AsNoTracking()
            .Select(form => new { form.Id, form.Name, Within = form.Project.Name, IsWithinDeleted = form.Project.DeletedAt != null, form.DeletedBy, DeletedAt = form.DeletedAt!.Value })
            .ToListAsync(cancellationToken);
        return rows.Select(row => DeletedItem.From(Kind, new DeletedReadout(row.Id, row.Name, row.Within, row.DeletedBy!, row.DeletedAt)
        {
            DeletedWithin = row.IsWithinDeleted ? new DeletedContainer(DeletedKind.Project, row.Within) : null,
        })).ToList();
    }

    protected override async Task HoldAsync(long id, Func<Task> decide, CancellationToken cancellationToken)
    {
        if (await Deleted.Where(form => form.Id == id).Select(form => new TeamHold(form.Project.TeamId, new[] { form.ProjectId })).ToListAsync(cancellationToken) is [TeamHold hold])
            await Changes.ChangeOnTeamAsync(hold, decide, cancellationToken);
    }

    protected override async Task BringBackAsync(Form item, CancellationToken cancellationToken)
    {
        var project = await Db.Projects.Where(held => held.Id == item.ProjectId).Select(held => new { held.Team.RetiredAt }).SingleOrDefaultAsync(cancellationToken)
                      ?? throw new RefusedException(Refusal.DeletedWithin);
        if (item.Audience != FormAudience.Nobody && project.RetiredAt > item.DeletedAt)
        {
            item.Audience = FormAudience.Nobody;
            Record(item, ProjectActivityKind.FormClosed);
        }

        item.Restore();
        Record(item, ProjectActivityKind.FormRestored);
        await rules.QueueUsersAsync(new NamedThings(RuleThing.Form, [item.Id]), cancellationToken);
    }

    protected override Expression<Func<Attachment, bool>> IsFileOf(long id) => file => file.FormId == id;

    protected override Task KeepNamesAsync(IQueryable<Form> rows, CancellationToken cancellationToken) => ruleNames.KeepFormsAsync(rows, cancellationToken);

    private void Record(Form form, ProjectActivityKind kind) => activity.Record(form.ProjectId, new ProjectActivityChange(kind) { ToLabelOrName = form.Name });
}
