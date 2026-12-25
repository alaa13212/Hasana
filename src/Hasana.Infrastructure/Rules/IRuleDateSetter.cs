using Hasana.Application.Refusals;

namespace Hasana.Infrastructure.Rules;

/// <summary>Sets, moves and clears the dates of tasks for Rules.</summary>
internal interface IRuleDateSetter
{
    /// <summary>
    ///     Gives the task of <paramref name="deed" /> the date its effect names, or clears it, by the rules of the dates and with the right the Rule has to them; refuses with
    ///     <see cref="Refusal.RuleDateMissing" /> a day counted from a date the task lacks. No Rule that led to the change starts again when a day comes that is counted from the new date.
    /// </summary>
    Task SetAsync(RuleDeed deed, CancellationToken cancellationToken);
}
