using Hasana.Application.TaskTemplates;

namespace Hasana.Infrastructure.TaskTemplates;

/// <summary>The ids of the tasks made from a Task template, the task's first and then its subtasks', with what was left out of them.</summary>
internal sealed record MadeTasks(IReadOnlyList<long> TaskIds, TemplateLeftOut LeftOut);
