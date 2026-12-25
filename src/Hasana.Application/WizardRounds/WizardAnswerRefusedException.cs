using Hasana.Application.Refusals;
using Hasana.Domain.WizardRounds;

namespace Hasana.Application.WizardRounds;

/// <summary>An answer to a Wizard round, <paramref name="reply" />, refused with <paramref name="reason" />.</summary>
public sealed class WizardAnswerRefusedException(Refusal reason, WizardReply reply) : RefusedException(reason)
{
    /// <summary>The reason, and the question and row of the answer.</summary>
    public override string Message => $"{base.Message} Question {reply.QuestionId}{(reply.LineId is null ? string.Empty : $", row {reply.LineId}")}. No answer of the call was saved.";
}
