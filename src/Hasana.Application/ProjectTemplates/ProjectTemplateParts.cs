using Hasana.Application.Rules;
using Hasana.Application.TaskTemplates;

namespace Hasana.Application.ProjectTemplates;

/// <summary>What a project template gives new projects beside their settings: its Forms and Rules in their order, and its Task templates by name.</summary>
public sealed record ProjectTemplateParts(IReadOnlyList<TemplateFormSummary> Forms, ProjectRules Rules, IReadOnlyList<TaskTemplateSummary> TaskTemplates)
{
    /// <summary>The parts of a project template as they were read.</summary>
    public static ProjectTemplateParts From(ProjectTemplatePartsReadout readout) => new(readout.Forms, readout.Rules, readout.TaskTemplates);
}
