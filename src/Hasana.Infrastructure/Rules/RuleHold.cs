using Hasana.Domain.Rules;
using Hasana.Infrastructure.Changes;

namespace Hasana.Infrastructure.Rules;

/// <summary>What a change of a Rule or by one holds: the project or the team of the Intake it belongs to, and the project with <paramref name="OtherProjectId" />, if any.</summary>
internal readonly record struct RuleHold(RuleHolder Holder, long? OtherProjectId = null)
{
    /// <summary>Runs <paramref name="decide" /> through <paramref name="changes" />, holding these.</summary>
    public Task ChangeAsync(IWorkChanges changes, Func<Task> decide, CancellationToken cancellationToken)
    {
        long[] projectIds = new[] { Holder.ProjectId, OtherProjectId }.OfType<long>().Distinct().ToArray();
        return Holder.TeamId is { } teamId
            ? changes.ChangeOnTeamAsync(new TeamHold(teamId, projectIds), decide, cancellationToken)
            : changes.ChangeOnProjectsAsync(projectIds, decide, cancellationToken);
    }
}
