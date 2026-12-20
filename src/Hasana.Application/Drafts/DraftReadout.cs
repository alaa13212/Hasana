using Hasana.Domain.Tasks;

namespace Hasana.Application.Drafts;

/// <summary>What is read beside one of the caller's drafts to restore it.</summary>
/// <param name="Task">The task the draft is on, as it is now.</param>
/// <param name="Text">The draft's text with its mentions named for editing.</param>
public readonly record struct DraftReadout(TaskItem Task, string Text);
