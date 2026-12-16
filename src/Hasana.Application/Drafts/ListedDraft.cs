using Hasana.Domain.Drafts;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Drafts;

/// <summary>A draft to list, with its task and the start of its text in plain words.</summary>
public readonly record struct ListedDraft(Draft Draft, TaskItem Task, string Excerpt);
