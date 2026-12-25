using Hasana.Application.Decisions;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A task's Decision request as an agent reads it, as its last round stands, with its context and answer as Markdown.</summary>
/// <param name="Decider">The name of the person asked; null while a team waits to choose one.</param>
/// <param name="Outcome">What the decider did; null while the request waits for them.</param>
public sealed record AgentDecisionRequest(
    long Id,
    int Round,
    string Question,
    string Context,
    IReadOnlyList<string> Options,
    string? Decider,
    DecisionOutcome? Outcome,
    string? Picked,
    string Answer)
{
    /// <summary>The last round of <paramref name="request" />, with its texts as <paramref name="texts" /> has them.</summary>
    public static AgentDecisionRequest From(DecisionRequestView request, AgentDecisionTexts texts)
    {
        DecisionRoundView round = request.Rounds.MaxBy(candidate => candidate.Number)!;
        return new AgentDecisionRequest(request.Id, round.Number, round.Question, texts.Context, round.Options.Select(option => option.Name).ToList(), round.Decider?.Name, round.Outcome,
            round.Options.FirstOrDefault(option => option.IsChosen)?.Name, texts.Answer);
    }
}
