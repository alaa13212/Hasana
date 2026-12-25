namespace Hasana.Application.Drafts;

/// <summary>What is read beside one of the caller's drafts to restore it.</summary>
/// <param name="IsTaskClosed">Whether the task the draft comments on is closed now.</param>
/// <param name="Text">The draft's text with its mentions named for editing, as <paramref name="NextSteps" /> has them.</param>
public readonly record struct DraftReadout(bool IsTaskClosed, string Text, string NextSteps);
