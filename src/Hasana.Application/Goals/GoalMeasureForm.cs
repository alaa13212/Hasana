using System.Text.Json.Serialization;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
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
    [RequiredText(Refusal.InvalidGoalUnit, GoalMeasure.MAX_UNIT_LENGTH, When = nameof(IsNumber))]
    public string Unit { get; set; } = string.Empty;

    [GoalNumber(When = nameof(IsMeasured))]
    public decimal? Start { get; set; }

    [GoalNumber(When = nameof(IsMeasured))]
    [LeftOut(Refusal.GoalTargetIsStart, When = nameof(IsTargetAtStart))]
    public decimal? Target { get; set; }

    [JsonIgnore]
    public bool IsMeasured => Kind != GoalMeasureKind.None;

    [JsonIgnore]
    public bool IsNumber => Kind == GoalMeasureKind.Number;

    [JsonIgnore]
    public bool IsTargetAtStart => IsMeasured && Start == Target;

    /// <summary>The measure asked for, with 0 for a number not answered yet.</summary>
    public GoalMeasure ToMeasure() => IsMeasured ? new GoalMeasure(Kind, IsNumber ? Unit.Trim() : string.Empty, Start.GetValueOrDefault(), Target.GetValueOrDefault()) : GoalMeasure.NONE;
}
