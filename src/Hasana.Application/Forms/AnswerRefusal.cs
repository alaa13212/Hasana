using Hasana.Application.Refusals;

namespace Hasana.Application.Forms;

/// <summary>An answer a Form was refused for: the id and words of its question, the words empty for a question the Form does not have, and the reason.</summary>
public sealed record AnswerRefusal(long QuestionId, string Question, Refusal Reason);
