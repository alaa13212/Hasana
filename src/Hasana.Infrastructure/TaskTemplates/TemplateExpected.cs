using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.SignIn;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Reviews;
using Hasana.Domain.TaskTemplates;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Reviews;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.TaskTemplates;

internal sealed class TemplateExpected(HasanaDbContext db, IDeliverableKinds kinds, ITaskReviewers reviewers, ICurrentSession session) : ITemplateExpected
{
    public async Task<ExpectedDeliverableOptions> ReadOptionsAsync(TaskTemplate template, CancellationToken cancellationToken)
    {
        long teamId = template.ProjectTemplate?.TeamId ?? template.Project!.TeamId;
        IReadOnlyList<DeliverableKind> offered = await kinds.ReadOfferedAsync(teamId, cancellationToken);
        List<Team> teams = await db.ReadTeamsInUseAsync(cancellationToken);
        ExpectedOfferReadout readout = new(offered, await ReadApproversAsync(template, teamId, cancellationToken), teams);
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
                if (added is not { KindId: null, Approver: null })
                    Require(added, options ??= await ReadOptionsAsync(template, cancellationToken));

                item ??= new TemplateExpectedDeliverable { TaskTemplateTask = task };
                (item.KindId, item.Name, item.Note, item.NamedApprover) = (values.KindId, values.Name, values.Note, values.Approver);
                kept.Add(item);
            }

            db.TemplateExpectedDeliverables.RemoveRange(held.Values);
            db.TemplateExpectedDeliverables.AddRange(kept.Where(item => item.Id == 0));
        }
    }

    /// <summary>Refuses unless <paramref name="options" /> offer the kind and the approver that <paramref name="added" /> names. The assignee of the task is let through: it may be given to them after they were named.</summary>
    private static void Require(ExpectedDeliverableValues added, ExpectedDeliverableOptions options)
    {
        if (added.KindId is { } kindId && options.Kinds.All(kind => kind.Id != kindId))
            throw new RefusedException(Refusal.UnknownDeliverableKind);

        if (added.Approver is { } approver && options.Find(approver) is null)
            throw new RefusedException(approver.Kind == ExpectedApproverKind.Role ? Refusal.UnknownTemplateRole : Refusal.ReviewReviewerNotAllowed);
    }

    /// <summary>The people the caller may name to approve work of <paramref name="template" />, which is of the team with <paramref name="teamId" />, themselves and its required reviewers among them, by name.</summary>
    private async Task<IReadOnlyList<PersonSummary>> ReadApproversAsync(TaskTemplate template, long teamId, CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        HashSet<long> named = [callerId, .. await reviewers.ReadNearIdsAsync(callerId, cancellationToken)];
        named.UnionWith(template.ProjectTemplateId is { } projectTemplateId
            ? await db.ProjectTemplateRequiredReviewers.Where(rule => rule.ProjectTemplateId == projectTemplateId).Select(rule => rule.PersonId).ToListAsync(cancellationToken)
            : await db.ProjectRequiredReviewers.Where(rule => rule.ProjectId == template.ProjectId).Select(rule => rule.PersonId).ToListAsync(cancellationToken));
        return (await reviewers.ReadEligibleAsync(teamId, cancellationToken)).Where(person => named.Contains(person.Id)).ToList();
    }
}
