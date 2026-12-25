using System.Text.Json.Serialization;
using Hasana.Application.Projects;
using Hasana.Application.Validation;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What posting a Status update of a goal asks, with the new current value of one measured by hand.</summary>
public sealed class NewGoalStatusUpdateForm : StatusUpdateContentBase<GoalStatus>
{
    public long GoalId { get; set; }

    /// <summary>The number of the progress line the caller saw.</summary>
    public int Line { get; set; }

    /// <summary>The new current value; null to leave it as it is.</summary>
    [GoalNumber(When = nameof(HasNumber))]
    public decimal? Number { get; set; }

    [JsonIgnore]
    public bool HasNumber => Number is not null;
}
