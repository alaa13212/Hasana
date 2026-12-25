using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Who reads and changes the Rules of a project or an Intake, and where their changes are listed.</summary>
internal interface IRuleAccess
{
    /// <summary>The project or team <paramref name="holder" /> is, for a caller who may read its Rules; refuses with <see cref="Refusal.UnknownProject" /> or <see cref="Refusal.UnknownTeam" />.</summary>
    Task<RulePlace> ReadAsync(RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync" />, refusing with <see cref="Refusal.RuleChangeNotAllowed" /> unless the caller may change the Rules too.</summary>
    Task RequireChangeAsync(RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>Lists <paramref name="news" /> in the activity of the Rule's project, or in the policy change list of the team whose Intake it is of.</summary>
    Task RecordAsync(RuleNews news, CancellationToken cancellationToken);
}
