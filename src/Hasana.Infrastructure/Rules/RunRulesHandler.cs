using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.Tasks;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Rules;

/// <summary>Runs the Rules a change started, each with the rights of a plain member of its project's team, skipping the actions refused to it.</summary>
internal sealed class RunRulesHandler(HasanaDbContext db, IChangeActor actor, ITaskService tasks, ITaskHomeService homes, ILogger<RunRulesHandler> logger) : IJobHandler<RunRules>
{
    public async Task HandleAsync(RunRules job, CancellationToken cancellationToken)
    {
        foreach (long ruleId in job.RuleIds)
        {
            Rule? rule = await db.Rules.Running().AsNoTracking().Include(item => item.Project).Include(item => item.Actions).SingleOrDefaultAsync(item => item.Id == ruleId, cancellationToken);
            if (rule is null)
                continue;

            actor.ActAs(SystemActor.OfRule(rule, job.SetOffBy));
            foreach (RuleAction action in rule.Actions.OrderBy(action => action.Position))
                await TryRunAsync(new RuleStep(job.TaskId, rule, action), cancellationToken);
        }
    }

    private async Task TryRunAsync(RuleStep step, CancellationToken cancellationToken)
    {
        try
        {
            await RunAsync(step, cancellationToken);
        }
        catch (RefusedException refused)
        {
            logger.LogInformation("Rule {RuleId} of project {ProjectId} skipped action {Position} on task {TaskId}: {Refusal}",
                step.Rule.Id, step.Rule.ProjectId, step.Action.Position, step.TaskId, refused.Reason);
        }
    }

    private async Task RunAsync(RuleStep step, CancellationToken cancellationToken)
    {
        switch (step.Action)
        {
            case { Kind: RuleActionKind.MoveToSection, SectionId: { } sectionId }:
                await homes.MoveTaskAsync(new MoveTaskForm { TaskId = step.TaskId, ProjectId = step.Rule.ProjectId, SectionId = sectionId }, cancellationToken);
                break;
            case { Kind: RuleActionKind.MoveToSection }:
                throw new RefusedException(Refusal.UnknownSection);
            case { Kind: RuleActionKind.SetStatus, Status: { } status }:
                await tasks.SetStatusAsync(new TaskStatusForm { TaskId = step.TaskId, Status = status }, cancellationToken);
                break;
            default:
                throw new InvalidOperationException($"Rule {step.Rule.Id} has an action of kind {step.Action.Kind} with nothing to do.");
        }
    }

    private readonly record struct RuleStep(long TaskId, Rule Rule, RuleAction Action);
}
