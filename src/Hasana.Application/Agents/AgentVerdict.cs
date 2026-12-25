using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A verdict as an agent reads it, with the round it answered and its words as Markdown.</summary>
public sealed record AgentVerdict(string Reviewer, int Round, Verdict Verdict, string Comment, DateTimeOffset At);
