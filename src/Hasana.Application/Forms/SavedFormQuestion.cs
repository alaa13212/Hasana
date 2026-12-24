namespace Hasana.Application.Forms;

/// <summary>The id a question has once its Form is saved, and those of its options by their keys.</summary>
public sealed record SavedFormQuestion(long Id, IReadOnlyDictionary<Guid, long> OptionIds);
