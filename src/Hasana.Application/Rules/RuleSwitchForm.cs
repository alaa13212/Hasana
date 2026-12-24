namespace Hasana.Application.Rules;

/// <summary>What switching a Rule on or off asks.</summary>
public sealed class RuleSwitchForm
{
    public long RuleId { get; set; }

    public bool IsOn { get; set; }
}
