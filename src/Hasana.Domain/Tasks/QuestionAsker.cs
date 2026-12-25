namespace Hasana.Domain.Tasks;

/// <summary>Whose question to the Requester is unanswered: the person with <paramref name="PersonId" />, or a Rule of the Intake of the team with <paramref name="TeamId" />; nobody's when both are null.</summary>
public readonly record struct QuestionAsker(long? PersonId, long? TeamId)
{
    /// <summary>Whether no question is unanswered.</summary>
    public bool IsNobody => PersonId is null && TeamId is null;
}
