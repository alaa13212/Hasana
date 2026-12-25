namespace Hasana.Application.Drafts;

/// <summary>What asking for the draft of a Form answers; <c>Draft</c> is null when there is none.</summary>
public sealed record FoundFormDraft(FormDraftView? Draft);
