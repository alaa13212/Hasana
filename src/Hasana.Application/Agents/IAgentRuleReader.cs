using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Application.Agents;

/// <summary>The Rules of projects and Intakes an agent reads, as its person may, and their runs; on the server only.</summary>
public interface IAgentRuleReader
{
    /// <summary>
    ///     The Rules of the project with <paramref name="projectId" /> or of the Intake of the team with <paramref name="teamId" />; refuses with <see cref="Refusal.AgentRulesNeedProjectOrTeam" />
    ///     unless exactly one is named, with <see cref="Refusal.UnknownProject" /> and with <see cref="Refusal.UnknownTeam" />.
    /// </summary>
    Task<AgentRules> ListRulesAsync(long? projectId, long? teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     The runs of a Rule of a project or an Intake in the last <see cref="RuleRun.DAYS_KEPT" /> days, the newest first, 50 at a time; refuses with <see cref="Refusal.UnknownRule" /> any other Rule and one of a project
    ///     the person may not read, and with <see cref="Refusal.InvalidAgentPage" />.
    /// </summary>
    Task<AgentPage<AgentRuleRun>> ListRunsAsync(long ruleId, string? cursor, CancellationToken cancellationToken);
}
