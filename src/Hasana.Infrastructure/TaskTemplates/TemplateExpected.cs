using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.TaskTemplates;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Reviews;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateExpected(HasanaDbContext db, IExpectedOffers offers) : ITemplateExpected
{
    public async Task<ExpectedDeliverableOptions> ReadOptionsAsync(TaskTemplate template, CancellationToken cancellationToken)
    {
        ExpectedOfferPlace place = new(template.ProjectTemplate?.TeamId ?? template.Project!.TeamId) { ProjectId = template.ProjectId, ProjectTemplateId = template.ProjectTemplateId };
        ExpectedOfferReadout readout = await offers.ReadAsync(place, cancellationToken);
        return ExpectedDeliverableOptions.InTemplate(readout, template.ProjectTemplate?.Roles ?? []);
    }

    public async Task SaveAsync(TaskTemplate template, IReadOnlyList<(TemplateTaskForm Wanted, TaskTemplateTask Task)> tasks, CancellationToken cancellationToken)
    {
        ExpectedDeliverableOptions? options = null;
        foreach ((TemplateTaskForm wanted, TaskTemplateTask task) in tasks)
        {
            Dictionary<long, TemplateExpectedDeliverable> held = task.Expected.ToDictionary(item => item.Id);
            List<TemplateExpectedDeliverable> kept = [];
            foreach (TemplateExpectedForm form in wanted.Expected)
            {
                TemplateExpectedDeliverable? item = form.Id is { } id && held.Remove(id, out TemplateExpectedDeliverable? own) ? own : null;
                ExpectedDeliverableValues values = form.ToValues();
                if (values is { KindId: null, Name.Length: 0 } && item is not { IsNameless: true })
                    throw new RefusedException(Refusal.MissingExpectedDeliverableName);

                ExpectedDeliverableValues added = values with { KindId = values.KindId == item?.KindId ? null : values.KindId, Approver = values.Approver == item?.NamedApprover ? null : values.Approver };
                if (added is not { KindId: null, Approver: null } && (options ??= await ReadOptionsAsync(template, cancellationToken)).CheckOffered(added) is { } refusal)
                    throw new RefusedException(refusal);

                item ??= new TemplateExpectedDeliverable { TaskTemplateTask = task };
                (item.KindId, item.Name, item.Note, item.NamedApprover) = (values.KindId, values.Name, values.Note, values.Approver);
                kept.Add(item);
            }

            db.TemplateExpectedDeliverables.RemoveRange(held.Values);
            db.TemplateExpectedDeliverables.AddRange(kept.Where(item => item.Id == 0));
        }
    }
}
