using Hasana.Application.TaskTemplates;
using Hasana.Domain.Comments;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>What <paramref name="Form" /> makes of a Task template, with the description of each of its tasks as it is stored.</summary>
internal sealed record WrittenTemplate(TaskTemplateForm Form, IReadOnlyList<StoredText> Descriptions);
