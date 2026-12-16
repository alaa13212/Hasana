using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>One of the caller's drafts as the screen that restores it shows it.</summary>
/// <param name="IsDescriptionChanged">Whether the task's description is no longer the one the draft started from.</param>
/// <param name="IsTaskClosedSince">Whether the task closed after the draft was started.</param>
public sealed record DraftView(
    DraftKind Kind,
    string Text,
    long Version,
    bool IsDescriptionChanged,
    bool IsTaskClosedSince,
    IReadOnlyList<DraftFileView> Files,
    IReadOnlyList<DraftLinkView> Links);
