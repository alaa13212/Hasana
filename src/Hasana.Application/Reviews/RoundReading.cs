namespace Hasana.Application.Reviews;

/// <summary>How the rounds of a deliverable or a Decision request are read: whether the reader may take attachments off the current one, and the texts as they see them.</summary>
public readonly record struct RoundReading(bool CanAttach, ReviewTexts Texts);
