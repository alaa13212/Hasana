using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>A draft to list, with what it belongs to and the start of its text in plain words.</summary>
public readonly record struct ListedDraft(Draft Draft, DraftItem Item, string Excerpt);
