using Hasana.Application.Rules;
using Hasana.Application.TaskTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What is read of the parts of a project template, each kind in the order it is shown.</summary>
public readonly record struct ProjectTemplatePartsReadout(ProjectRules Rules, IReadOnlyList<TemplateFormSummary> Forms, IReadOnlyList<TaskTemplateSummary> TaskTemplates);
