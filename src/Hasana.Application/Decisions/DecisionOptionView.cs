namespace Hasana.Application.Decisions;

/// <summary>An option as the pane shows it.</summary>
public sealed record DecisionOptionView(long Id, string Name, string TradeOff, bool IsChosen = false);
