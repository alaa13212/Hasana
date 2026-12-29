using Hasana.Application.Decisions;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A task's Decision request as an agent reads it, as its last round stands, with its context and answer as Markdown.</summary>
/// <param name="CanAnswer">Whether the request waits for the answer of the agent's person.</param>
/// <param name="Decider">The name of the person asked; null while a team waits to choose one.</param>
public sealed record AgentDecisionRequest(
    long Id,
    int Round,
    int Version,
    bool CanAnswer,
    string Question,
    string Context,
    IReadOnlyList<AgentDecisionOption> Options,
    string? Decider,
    DecisionOutcome? Outcome,
    string? Picked,
    string Answer)
{
    /// <summary>Whether declining the proposal is among its outcomes.</summary>
    public bool IsDeclineOffered { get; init; }

    /// <summary>The last round of <paramref name="request" />, with its texts as <paramref name="texts" /> has them.</summary>
    public static AgentDecisionRequest From(DecisionRequestView request, AgentDecisionTexts texts)
    {
        DecisionRoundView round = request.Rounds.MaxBy(candidate => candidate.Number)!;
        return new AgentDecisionRequest(request.Id, round.Number, request.Version, request.CanAnswer, round.Question, texts.Context, round.Options.Select(AgentDecisionOption.From).ToList(), round.Decider?.Name, round.Outcome,
            round.Options.FirstOrDefault(option => option.IsChosen)?.Name, texts.Answer)
        {
            IsDeclineOffered = round.Names is not { IsDeclineHidden: true },
        };
    }
}
