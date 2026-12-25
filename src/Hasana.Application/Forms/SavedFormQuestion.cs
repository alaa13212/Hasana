using Hasana.Domain.Forms;

namespace Hasana.Application.Forms;

/// <summary>The id a question has once its Form is saved, and those of its options by their keys.</summary>
public sealed record SavedFormQuestion(long Id, IReadOnlyDictionary<Guid, long> OptionIds)
{
    /// <summary>The ids of <paramref name="question" /> and its <paramref name="options" />.</summary>
    public static SavedFormQuestion From(FormQuestion question, IReadOnlyDictionary<Guid, FormOption> options) =>
        new(question.Id, options.ToDictionary(option => option.Key, option => option.Value.Id));
}
