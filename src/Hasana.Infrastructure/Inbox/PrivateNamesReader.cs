using Hasana.Domain.Inbox;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Inbox;

internal sealed class PrivateNamesReader(HasanaDbContext db) : IPrivateNamesReader
{
    public async Task<PrivateNames> ReadAsync(IReadOnlyCollection<InboxItem> items, CancellationToken cancellationToken)
    {
        ReadScope anybody = ReadScope.ANYBODY;
        long[] ids = items.Select(item => item.Id).ToArray();
        List<long> named = await db.InboxItems.Where(item => ids.Contains(item.Id) && item.GoalName == null && item.AsanaProjectId == null && (item.RuleId == null || item.Rule!.PersonId == null)
                                                                                   && (item.TaskId == null || db.Tasks.Where(anybody.Tasks).Any(task => task.Id == item.TaskId))
                                                                                   && (item.ProjectId == null || db.Projects.Where(anybody.Projects).Any(project => project.Id == item.ProjectId))
                                                                                   && (item.PortfolioId == null || db.Portfolios.Where(anybody.Portfolios).Any(portfolio => portfolio.Id == item.PortfolioId))
                                                                                   && (item.GoalId == null || db.Goals.Where(anybody.Goals).Any(goal => goal.Id == item.GoalId))
                                                                                   && (item.ProjectTemplateId == null || db.ProjectTemplates.Where(anybody.ProjectTemplates).Any(template => template.Id == item.ProjectTemplateId))
                                                                                   && (item.AccessRequestId == null || db.AccessRequests.Any(request => request.Id == item.AccessRequestId
                                                                                       && (db.Projects.Where(anybody.Projects).Any(project => project.Id == request.ProjectId)
                                                                                           || db.Portfolios.Where(anybody.Portfolios).Any(portfolio => portfolio.Id == request.PortfolioId)
                                                                                           || db.Goals.Where(anybody.Goals).Any(goal => goal.Id == request.GoalId)))))
            .Select(item => item.Id).ToListAsync(cancellationToken);
        List<long?> ruleIds = items.Select(item => item.RuleId).Where(id => id is not null).ToList();
        IReadOnlySet<long> knownRules = await db.ReadKnownRulesAsync(anybody, ruleIds, cancellationToken);
        return new PrivateNames(ids.Except(named).ToHashSet(), ruleIds.OfType<long>().Except(knownRules).ToHashSet());
    }
}
