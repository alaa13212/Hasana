using Hasana.Application.Refusals;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>Who reads and changes the Rules of a project, an Intake or a person, and where their changes are listed.</summary>
internal interface IRuleAccess
{
    /// <summary>The project, team or person <paramref name="holder" /> is, for a caller who may read its Rules; refuses with <see cref="Refusal.UnknownProject" />, <see cref="Refusal.UnknownTeam" /> or, for another person, <see cref="Refusal.UnknownRule" />.</summary>
    Task<RulePlace> ReadAsync(RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync" />, refusing with <see cref="Refusal.RuleChangeNotAllowed" /> unless the caller may change the Rules too.</summary>
    Task RequireChangeAsync(RuleHolder holder, CancellationToken cancellationToken);

    /// <summary>Lists <paramref name="news" /> in the activity of the Rule's project, or in the policy change list of the team whose Intake it is of. Nothing for one of a person.</summary>
    Task RecordAsync(RuleNews news, CancellationToken cancellationToken);
}
