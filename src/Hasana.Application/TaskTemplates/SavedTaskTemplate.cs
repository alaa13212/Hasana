namespace Hasana.Application.TaskTemplates;

/// <summary>A Task template made from another or from a task, with what was left out of it.</summary>
public sealed record SavedTaskTemplate(long TemplateId, TemplateLeftOut LeftOut);
