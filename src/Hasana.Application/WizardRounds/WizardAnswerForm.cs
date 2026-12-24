using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>One person's answer to a question of a Wizard round: an option, words or a number, with a note or not; empty to leave the question open.</summary>
public sealed class WizardAnswerForm
{
    public const int MAX_TEXT_LENGTH = 10_000;

    /// <summary>The id of the attachment that is the round.</summary>
    public long AttachmentId { get; set; }

    /// <summary>The id of the question or follow-up in the round.</summary>
    public string QuestionId { get; set; } = string.Empty;

    /// <summary>The id of the question's row; null for the question itself.</summary>
    public string? LineId { get; set; }

    /// <summary>The label of the option picked.</summary>
    public string? Choice { get; set; }

    [MaxTextLength(Refusal.WizardAnswerTooLong, MAX_TEXT_LENGTH)]
    public string Typed { get; set; } = string.Empty;

    public decimal? Number { get; set; }

    [MaxTextLength(Refusal.WizardAnswerTooLong, MAX_TEXT_LENGTH)]
    public string Note { get; set; } = string.Empty;

    /// <summary>The form that saves <paramref name="reply" /> to the round with <paramref name="attachmentId" />.</summary>
    public static WizardAnswerForm Of(long attachmentId, WizardReply reply) => new()
    {
        AttachmentId = attachmentId,
        QuestionId = reply.QuestionId,
        LineId = reply.LineId,
        Choice = reply.Choice,
        Typed = reply.Typed ?? string.Empty,
        Number = reply.Number,
        Note = reply.Note,
    };

    /// <summary>The answer as given; blank words are none.</summary>
    public WizardReply ToReply() => new(QuestionId, LineId)
    {
        Choice = Choice,
        Typed = string.IsNullOrWhiteSpace(Typed) ? null : Typed,
        Number = Number,
        Note = string.IsNullOrWhiteSpace(Note) ? string.Empty : Note,
    };
}
