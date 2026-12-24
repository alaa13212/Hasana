using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.WizardRounds;

/// <summary>One stored <see cref="WizardReply" /> of a set.</summary>
[PrimaryKey(nameof(SetId), nameof(QuestionId), nameof(LineId))]
public sealed class WizardAnswer : IWorkRecord
{
    /// <summary>The longest id a question or row may have.</summary>
    public const int MAX_ID_LENGTH = 200;

    public long SetId { get; set; }

    /// <summary>The id of the question or follow-up in the round's file.</summary>
    [StringLength(MAX_ID_LENGTH)] public string QuestionId { get; set; } = string.Empty;

    /// <summary>The id of the row; empty for the question itself.</summary>
    [StringLength(MAX_ID_LENGTH)] public string LineId { get; set; } = string.Empty;

    public string? Choice { get; set; }

    public string? Typed { get; set; }

    public decimal? Number { get; set; }

    public string Note { get; set; } = string.Empty;

    public WizardAnswerSet Set { get; set; } = null!;

    /// <summary>An answer that stores <paramref name="reply" />.</summary>
    public static WizardAnswer Of(WizardReply reply)
    {
        WizardAnswer answer = new() { QuestionId = reply.QuestionId, LineId = reply.LineId ?? string.Empty };
        answer.Take(reply);
        return answer;
    }

    /// <summary>Puts what <paramref name="reply" /> says in place of what was said.</summary>
    public void Take(WizardReply reply) => (Choice, Typed, Number, Note) = (reply.Choice, reply.Typed, reply.Number, reply.Note);

    public WizardReply ToReply() => new(QuestionId, LineId.Length == 0 ? null : LineId) { Choice = Choice, Typed = Typed, Number = Number, Note = Note };
}
