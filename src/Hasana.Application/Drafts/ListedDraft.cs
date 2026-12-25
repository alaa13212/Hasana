using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>A draft to list, with what it belongs to, the start of its text in plain words, and how many files and links it holds.</summary>
public readonly record struct ListedDraft(Draft Draft, DraftItem Item, string Excerpt, int AttachmentCount);
