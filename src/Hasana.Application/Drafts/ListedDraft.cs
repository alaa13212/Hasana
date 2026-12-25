using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Drafts;

/// <summary>A draft to list, with its task unless it answers a Form, the start of its text in plain words, and how many files and links it holds.</summary>
public readonly record struct ListedDraft(Draft Draft, TaskItem? Task, string Excerpt, int AttachmentCount);
