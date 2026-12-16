namespace Hasana.Application.Drafts;

/// <summary>What asking for a draft answers; <c>Draft</c> is null when there is none to show.</summary>
public sealed record FoundDraft(DraftView? Draft);
