using Hasana.Application.Rules;

namespace Hasana.Server.Client.Components;

/// <summary>Looks for the Rules and Forms that use something the person is about to remove.</summary>
public interface IRuleUseLookup
{
    /// <summary>How long the search may take before it is given up.</summary>
    static readonly TimeSpan READ_LIMIT = TimeSpan.FromSeconds(5);

    /// <summary>The Rules and Forms that use what <paramref name="query" /> asks about; null when that is refused, fails, is cancelled or takes longer than <see cref="READ_LIMIT" />.</summary>
    Task<RulesAndFormsInUse?> FindAsync(RuleUseQuery query, CancellationToken cancellationToken);
}
