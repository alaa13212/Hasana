using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Rules;

internal sealed class RuleService(
    HasanaDbContext db,
    IWorkChanges changes,
    IProjectAccess projects,
    IProjectActivityLog activity,
    ICurrentSession session,
    TimeProvider clock) : IRuleService
{
    public async Task<ProjectRules> GetRulesAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await projects.RequireReadAsync(projectId, cancellationToken);
        List<RuleSection> sections = await db.Sections.Where(section => section.ProjectId == projectId).OrderBy(section => section.Position).ThenBy(section => section.Id)
            .Select(RuleSection.FROM_SECTION).ToListAsync(cancellationToken);
        List<Rule> rules = await InOrder(projectId).AsNoTracking().ToListAsync(cancellationToken);
        return new ProjectRules(project.Id, project.Name, await CanChangeAsync(project, cancellationToken), project.IsCompleted, sections, rules.Select(RuleView.From).ToList());
    }

    public async Task<long> SaveRuleAsync(RuleForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        Rule? saved = null;
        await ChangeRulesAsync(form.ProjectId, async rules =>
        {
            await RequireSectionsAsync(form, cancellationToken);
            if (form.RuleId is { } ruleId)
            {
                saved = rules.Find(rule => rule.Id == ruleId) ?? throw new RefusedException(Refusal.UnknownRule);
                if (IsAsSaved(form, saved))
                    return;

                Write(form, saved);
                Record(saved, ProjectActivityKind.RuleChanged);
                return;
            }

            if (rules.Count >= Rule.MAX_PER_PROJECT)
                throw new RefusedException(Refusal.TooManyRules);

            saved = new Rule { ProjectId = form.ProjectId, Position = rules.Count + 1, IsOn = true };
            Write(form, saved);
            db.Rules.Add(saved);
            Record(saved, ProjectActivityKind.RuleMade);
        }, cancellationToken);
        return saved!.Id;
    }

    public Task SetOnAsync(RuleSwitchForm form, CancellationToken cancellationToken) =>
        ChangeRuleAsync(form.RuleId, (_, rule) =>
        {
            if (rule.IsOn == form.IsOn)
                return;

            rule.IsOn = form.IsOn;
            Record(rule, form.IsOn ? ProjectActivityKind.RuleSwitchedOn : ProjectActivityKind.RuleSwitchedOff);
        }, cancellationToken);

    public Task MoveRuleAsync(MoveRuleForm form, CancellationToken cancellationToken) =>
        ChangeRuleAsync(form.RuleId, (rules, rule) => rules.Move(rule, form.Places), cancellationToken);

    public Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken) =>
        ChangeRuleAsync(ruleId, (rules, rule) =>
        {
            rules.Remove(rule);
            PositionedList.Number(rules);
            db.RuleActions.RemoveRange(rule.Actions);
            rule.Remove(clock.GetUtcNow());
            Record(rule, ProjectActivityKind.RuleDeleted);
        }, cancellationToken);

    /// <summary>Whether <paramref name="rule" /> holds what <paramref name="form" /> says already.</summary>
    private static bool IsAsSaved(RuleForm form, Rule rule) =>
        form.Name.Trim() == rule.Name && form.Trigger.ToTrigger() == rule.Trigger
                                      && form.Actions.Select(action => (action.Kind, action.SectionId, action.Status))
                                          .SequenceEqual(rule.Actions.Select(action => ((RuleActionKind?)action.Kind, action.SectionId, action.Status)));

    /// <summary>Gives <paramref name="rule" /> the name, trigger and actions of <paramref name="form" />.</summary>
    private void Write(RuleForm form, Rule rule)
    {
        rule.Name = form.Name.Trim();
        rule.StartOn(form.Trigger.ToTrigger()!.Value);
        db.RuleActions.RemoveRange(rule.Actions);
        rule.Actions = form.Actions.Select(action => new RuleAction { Kind = action.Kind!.Value, SectionId = action.SectionId, Status = action.Status }).ToList();
        PositionedList.Number(rule.Actions);
    }

    /// <summary>The standing Rules of the project with <paramref name="projectId" /> and their actions, in the order they run.</summary>
    private IQueryable<Rule> InOrder(long projectId) =>
        db.Rules.Standing().Where(rule => rule.ProjectId == projectId).Include(rule => rule.Actions.OrderBy(action => action.Position)).OrderBy(rule => rule.Position).ThenBy(rule => rule.Id);

    /// <summary>Changes the Rules of a project whose Rules the caller may change, holding the project.</summary>
    private Task ChangeRulesAsync(long projectId, Func<List<Rule>, Task> change, CancellationToken cancellationToken) =>
        changes.ChangeOnProjectAsync(projectId, async () =>
        {
            if (!await CanChangeAsync(await projects.RequireReadAsync(projectId, cancellationToken), cancellationToken))
                throw new RefusedException(Refusal.RuleChangeNotAllowed);

            await change(await InOrder(projectId).ToListAsync(cancellationToken));
        }, cancellationToken);

    /// <summary>As <see cref="ChangeRulesAsync" />, for the Rule with <paramref name="ruleId" /> among them; refuses with <see cref="Refusal.UnknownRule" />.</summary>
    private async Task ChangeRuleAsync(long ruleId, Action<List<Rule>, Rule> change, CancellationToken cancellationToken)
    {
        long projectId = await db.Rules.Where(rule => rule.Id == ruleId).Select(rule => (long?)rule.ProjectId).SingleOrDefaultAsync(cancellationToken) ?? throw new RefusedException(Refusal.UnknownRule);
        try
        {
            await ChangeRulesAsync(projectId, rules =>
            {
                change(rules, rules.Find(rule => rule.Id == ruleId) ?? throw new RefusedException(Refusal.UnknownRule));
                return Task.CompletedTask;
            }, cancellationToken);
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.UnknownProject)
        {
            throw new RefusedException(Refusal.UnknownRule);
        }
    }

    /// <summary>Refuses with <see cref="Refusal.UnknownSection" /> unless every section <paramref name="form" /> names is one of its project.</summary>
    private async Task RequireSectionsAsync(RuleForm form, CancellationToken cancellationToken)
    {
        long[] named = form.Actions.Select(action => action.SectionId).Append(form.Trigger.SectionId).OfType<long>().Distinct().ToArray();
        if (await db.Sections.CountAsync(section => section.ProjectId == form.ProjectId && named.Contains(section.Id), cancellationToken) != named.Length)
            throw new RefusedException(Refusal.UnknownSection);
    }

    private async Task<bool> CanChangeAsync(Project project, CancellationToken cancellationToken) =>
        !session.IsAgent && await projects.CanWorkAsync(project.TeamId, cancellationToken);

    private void Record(Rule rule, ProjectActivityKind kind) => activity.Record(rule.ProjectId, new ProjectActivityChange(kind) { ToLabelOrName = rule.Name });
}
