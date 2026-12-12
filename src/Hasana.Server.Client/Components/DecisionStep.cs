using Hasana.Application.Decisions;

namespace Hasana.Server.Client.Components;

/// <summary>A round of a Decision request being asked or, when <paramref name="IsAnswer" />, answered.</summary>
public sealed record DecisionStep(DecisionRoundView Round, bool IsAnswer = false);
