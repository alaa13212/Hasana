using Hasana.Application.WizardRounds;

namespace Hasana.Application.Agents;

/// <summary>An agent's answer to one question, follow-up or row of a Wizard round; with nothing but the ids it takes the agent's own answer back.</summary>
/// <param name="QuestionId">The id of the question or follow-up in the round.</param>
/// <param name="LineId">The id of the question's row; none for the question itself.</param>
public sealed record AgentWizardAnswer(
    string QuestionId,
    string? LineId = null,
    string? Choice = null,
    string? Typed = null,
    decimal? Number = null,
    IReadOnlyList<string>? Order = null,
    IReadOnlyList<string>? Winners = null,
    string? Note = null)
{
    /// <summary>The form that saves it to the round with <paramref name="attachmentId" />.</summary>
    public WizardAnswerForm ToForm(long attachmentId) => new()
    {
        AttachmentId = attachmentId,
        QuestionId = QuestionId,
        LineId = LineId,
        Choice = Choice,
        Typed = Typed ?? string.Empty,
        Number = Number,
        Order = Order,
        Winners = Winners,
        Note = Note ?? string.Empty,
    };
}
