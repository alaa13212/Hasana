using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>What changing how a goal is measured asks.</summary>
public sealed class GoalMeasureForm
{
    public long GoalId { get; set; }

    /// <summary>The number of the progress line the caller saw.</summary>
    public int Line { get; set; }

    /// <summary>The measure the caller saw.</summary>
    public GoalMeasure Seen { get; set; } = GoalMeasure.NONE;

    [DefinedValue(Refusal.UnknownGoalMeasure)]
    public GoalMeasureKind Kind { get; set; }

    /// <summary>What a number counts; passed over for any other way.</summary>
    [RequiredText(Refusal.InvalidGoalUnit, GoalMeasure.MAX_UNIT_LENGTH, When = nameof(HasUnit))]
    public string Unit { get; set; } = string.Empty;

    /// <summary>The starting value; passed over, as is <see cref="Target" />, for a way that has none.</summary>
    [GoalNumber(When = nameof(HasEnds))]
    public decimal? Start { get; set; }

    [GoalNumber(When = nameof(HasEnds))]
    [LeftOut(Refusal.GoalTargetIsStart, When = nameof(IsTargetAtStart))]
    public decimal? Target { get; set; }

    [JsonIgnore]
    public bool HasEnds => Kind.HasEnds();

    [JsonIgnore]
    public bool HasUnit => Kind.HasUnit();

    [JsonIgnore]
    public bool IsTargetAtStart => HasEnds && Start == Target;

    /// <summary>The measure asked for, with 0 for a number not answered yet.</summary>
    public GoalMeasure ToMeasure()
    {
        if (HasEnds)
            return new GoalMeasure(Kind, HasUnit ? Unit.Trim() : string.Empty, Start.GetValueOrDefault(), Target.GetValueOrDefault());

        return Kind.IsAverage() ? GoalMeasure.AverageOf(Kind) : GoalMeasure.NONE;
    }
}
