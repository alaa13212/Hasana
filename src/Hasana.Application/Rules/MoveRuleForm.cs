using Hasana.Application.Positions;

namespace Hasana.Application.Rules;

/// <summary>What moving a Rule among its project's Rules asks.</summary>
public sealed class MoveRuleForm : MoveByPlacesFormBase
{
    public long RuleId { get; set; }
}
