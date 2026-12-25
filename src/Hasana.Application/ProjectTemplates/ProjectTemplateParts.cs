using Hasana.Application.Rules;
using Hasana.Application.TaskTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What a project template gives new projects beside their settings: its Forms and Rules in their order, and its Task templates by name.</summary>
public sealed record ProjectTemplateParts(IReadOnlyList<TemplateFormSummary> Forms, ProjectRules Rules, IReadOnlyList<TaskTemplateSummary> TaskTemplates);
