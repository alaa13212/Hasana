namespace Hasana.Application.TaskTemplates;

/// <summary>A task made from a Task template, with what the template holds that was left out of it.</summary>
public sealed record TaskFromTemplate(long TaskId, TemplateLeftOut LeftOut);
