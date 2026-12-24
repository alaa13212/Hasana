using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.Rules;

/// <summary>Makes, changes, orders, switches and deletes a project's Rules.</summary>
[RemoteService]
public interface IRuleService
{
    /// <summary>The Rules of a project the caller may read, in the order they run, with what they name.</summary>
    Task<ProjectRules> GetRulesAsync(long projectId, CancellationToken cancellationToken);

    /// <summary>
    ///     Everything a Rule of the project may name, and what the Rule with <paramref name="ruleId" />, null for a new one, names already; refuses with
    ///     <see cref="Refusal.RuleChangeNotAllowed" /> whoever may not change the project's Rules.
    /// </summary>
    Task<RuleChoices> GetRuleChoicesAsync(long projectId, long? ruleId, CancellationToken cancellationToken);

    /// <summary>
    ///     Makes a Rule, last in its project's order and switched on, or changes one; answers its id. Refuses with <see cref="Refusal.IncompleteRule" /> one that
    ///     misses its trigger, an action or what either names.
    /// </summary>
    Task<long> SaveRuleAsync(RuleForm form, CancellationToken cancellationToken);

    /// <summary>Switches a Rule on or off.</summary>
    Task SetOnAsync(RuleSwitchForm form, CancellationToken cancellationToken);

    /// <summary>Moves a Rule among its project's Rules.</summary>
    Task MoveRuleAsync(MoveRuleForm form, CancellationToken cancellationToken);

    /// <summary>Deletes a Rule for good.</summary>
    Task DeleteRuleAsync(long ruleId, CancellationToken cancellationToken);
}
