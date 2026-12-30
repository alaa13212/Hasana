using Hasana.Application.Decisions;

namespace Hasana.Server.Client.Components;

/// <summary>What the person writes in answer to the Decision requests of a task, kept while the task stays open.</summary>
/// <param name="onSent">Runs when an answer is no longer on its way, taken or refused.</param>
public sealed class TypedAnswers(Action onSent)
{
    private readonly Dictionary<long, TypedAnswer> _answers = new();

    /// <summary>Whether any holds words that were not sent.</summary>
    public bool HasWords => _answers.Values.Any(answer => answer.HasWords);

    /// <summary>The answer to the request with <paramref name="decisionId" />, which was followed before.</summary>
    public TypedAnswer Of(long decisionId) => _answers[decisionId];

    /// <summary>Keeps an answer to <paramref name="decision" />, beside its question while that is asked of the person.</summary>
    public void Follow(DecisionRequestView decision)
    {
        if (!_answers.TryGetValue(decision.Id, out TypedAnswer? answer))
            _answers[decision.Id] = answer = new TypedAnswer(onSent);

        if (decision.CanAnswer)
            answer.Question = decision.Rounds[^1].Question;
    }

    /// <summary>The answers with words that none of <paramref name="requests" /> takes from the person, by the id of their request.</summary>
    public IReadOnlyList<KeyValuePair<long, TypedAnswer>> LeftBy(IReadOnlyList<DecisionRequestView> requests) =>
        _answers.Where(answer => answer.Value.HasWords && !requests.Any(decision => decision.Id == answer.Key && decision.CanAnswer)).ToList();

    /// <summary>Forgets what was written in answer to the request with <paramref name="decisionId" />.</summary>
    public void Discard(long decisionId) => _answers[decisionId] = new TypedAnswer(onSent);
}
