namespace Hasana.Application.Forms;

/// <summary>A Form once it is saved: how many times it has been, and the ids of its questions and their options, in the order they are asked.</summary>
public sealed record SavedForm(int Saves, IReadOnlyList<SavedFormQuestion> Questions);
