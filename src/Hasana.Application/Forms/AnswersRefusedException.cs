using Hasana.Application.Refusals;

namespace Hasana.Application.Forms;

/// <summary>Answers a Form refuses, at least one, each with its question; the reason is that of the first.</summary>
public sealed class AnswersRefusedException(IReadOnlyList<AnswerRefusal> answers) : RefusedException(answers[0].Reason)
{
    /// <summary>The refused answers, in the order their questions are asked.</summary>
    public IReadOnlyList<AnswerRefusal> Answers { get; } = answers;
}
