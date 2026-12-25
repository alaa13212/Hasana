using Hasana.Application.Positions;

namespace Hasana.Application.Rules;

/// <summary>What moving a Rule among those of its project or Intake asks.</summary>
public sealed class MoveRuleForm : MoveByPlacesFormBase
{
    public long RuleId { get; set; }
}
