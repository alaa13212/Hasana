using Hasana.Application.Forms;
using Hasana.Domain.Forms;

namespace Hasana.Infrastructure.Forms;

/// <summary>A question written to its Form, with its options by the keys they were saved under.</summary>
internal sealed record WrittenQuestion(FormQuestion Question, IReadOnlyDictionary<Guid, FormOption> Options)
{
    /// <summary>The ids of the question and its options, once saved.</summary>
    public SavedFormQuestion ToSaved() => new(Question.Id, Options.ToDictionary(option => option.Key, option => option.Value.Id));
}
