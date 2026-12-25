namespace Hasana.Application.Agents;

/// <summary>The context and the answer of a Decision request's round as Markdown an agent reads.</summary>
public readonly record struct AgentDecisionTexts(string Context, string Answer);
