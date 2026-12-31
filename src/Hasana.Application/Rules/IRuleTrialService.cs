using Hasana.Application.Refusals;
using Hasana.Application.Search;
using Hasana.RemoteService;

namespace Hasana.Application.Rules;

/// <summary>Tries Rules on tasks, which changes neither, for those who may change the Rules of the project, the Intake or their own My Tasks; refuses others as <see cref="IRuleService" /> does.</summary>
[RemoteService]
public interface IRuleTrialService
{
    /// <summary>The tasks the caller may read that the Rule can be about, whose name has the words, open ones first and the newest first, at most <see cref="RuleTaskQuery.MAX_COUNT" />.</summary>
    Task<IReadOnlyList<SearchSuggestion>> FindTasksAsync(RuleTaskQuery query, CancellationToken cancellationToken);

    /// <summary>
    ///     Which Branches of the Rule the task would take now, whatever starts the Rule, and which Expected deliverables its actions would add there or why one of those would be skipped;
    ///     whether another action would be allowed is not told. Only what both the caller and the Rule may read counts.
    ///     Refuses a task the caller may not read with <see cref="Refusal.UnknownTask" />.
    /// </summary>
    Task<RuleTrial> FindRouteAsync(RuleTrialForm form, CancellationToken cancellationToken);
}
