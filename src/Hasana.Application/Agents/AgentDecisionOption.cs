using Hasana.Application.Decisions;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A way to go that a Decision request offers, with what picking it gives up, as an agent reads it.</summary>
public sealed record AgentDecisionOption(long Id, string Name, string TradeOff)
{
    /// <summary>What <paramref name="option" /> shows.</summary>
    public static AgentDecisionOption From(DecisionOptionView option) => new(option.Id, option.Name, option.TradeOff);
}
