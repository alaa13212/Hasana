using Hasana.Application.Refusals;
using Hasana.Domain.Rules;
using Hasana.RemoteService;

namespace Hasana.Application.Rules;

/// <summary>Makes, changes, orders, switches and deletes the Rules of projects, Intakes and people.</summary>
[RemoteService]
public interface IRuleService
{
    /// <summary>The Rules of a project the caller may read, in the order they run, with what they name.</summary>
    Task<ProjectRules> GetRulesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>The Rules of the Intake of the team with <paramref name="teamId" />, in the order they run, for whoever reads the Intake, with what they name that the caller may see; refuses with <see cref="Refusal.UnknownTeam" />.</summary>
    Task<ProjectRules> GetIntakeRulesAsync(long teamId, CancellationToken cancellationToken);

    /// <summary>The caller's own Rules on their My Tasks, in the order they run, with what they name that the caller may see; refuses an agent with <see cref="Refusal.UnknownRule" />.</summary>
    Task<ProjectRules> GetMyRulesAsync(CancellationToken cancellationToken);

    /// <summary>As <see cref="GetRuleChoicesAsync" /> for one of the caller's own Rules; refuses an agent with <see cref="Refusal.UnknownRule" />.</summary>
    Task<RuleChoices> GetMyRuleChoicesAsync(long? ruleId, CancellationToken cancellationToken);

    /// <summary>As <see cref="GetRuleChoicesAsync" /> for a Rule of the Intake of the team with <paramref name="teamId" />, for its lead and Dispatchers and those above.</summary>
    Task<RuleChoices> GetIntakeRuleChoicesAsync(long teamId, long? ruleId, CancellationToken cancellationToken);

    /// <summary>
    ///     Everything a Rule of the project may name, and what the Rule with <paramref name="ruleId" />, null for a new one, names already; refuses with
    ///     <see cref="Refusal.RuleChangeNotAllowed" /> whoever may not change the project's Rules.
    /// </summary>
    Task<RuleChoices> GetRuleChoicesAsync(long projectId, long? ruleId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a Rule, last in the order of its project, Intake or person and switched on, or changes one. Refuses with <see cref="Refusal.IncompleteRule" /> one that misses its trigger, an action, a Branch's conditions or what they name, with
    ///     <see cref="Refusal.TooManyRuleActions" />, <see cref="Refusal.TooManyRuleBranches" /> or <see cref="Refusal.RuleBranchesTooDeep" /> one that is too large, with <see cref="Refusal.InvalidFilter" /> conditions that ask for the
    ///     reader or name what the caller may not read, and with <see cref="Refusal.RuleSavedMeanwhile" /> a change of another version than the form's.
    /// </summary>
    Task<SavedRule> SaveRuleAsync(RuleForm form, CancellationToken cancellationToken);

    /// <summary>How many open tasks a Rule with these conditions would be about now, counting only those the caller may read; no number when a condition names something that is gone or the caller may not read.</summary>
    Task<RuleMatches> CountMatchesAsync(RuleMatchForm form, CancellationToken cancellationToken);

    /// <summary>The runs of a Rule in the last <see cref="RuleRun.DAYS_KEPT" /> days, for whoever may read its project or Intake, or whose Rule it is.</summary>
    Task<RuleRunList> GetRunsAsync(RuleRunsQuery query, CancellationToken cancellationToken);

    /// <summary>Adds a copy of a Rule right below it, switched off and without its runs; answers the copy's id.</summary>
    Task<long> DuplicateRuleAsync(DuplicateRuleForm form, CancellationToken cancellationToken);

    /// <summary>Switches a Rule on or off.</summary>
    Task SetOnAsync(RuleSwitchForm form, CancellationToken cancellationToken);

    /// <summary>Moves a Rule among those of its project, Intake or person.</summary>
    Task MoveRuleAsync(MoveRuleForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a Rule for good.</summary>
    Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken);
}
