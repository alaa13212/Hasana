namespace Hasana.Application.Drafts;

/// <summary>What is read beside one of the caller's drafts to restore it.</summary>
/// <param name="IsTaskClosed">Whether the task the draft comments on is closed now.</param>
/// <param name="Text">The draft's text with its mentions named for editing, as <paramref name="NextSteps" /> has them.</param>
public readonly record struct DraftReadout(bool IsTaskClosed, string Text, string NextSteps)
{
    /// <summary>The draft's text as sanitized HTML, as <see cref="NextStepsHtml" /> has its next steps.</summary>
    public string Html { get; init; } = string.Empty;

    public string NextStepsHtml { get; init; } = string.Empty;
}
