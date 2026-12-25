using Hasana.Application.Search;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Application.Rules;

/// <summary>The Rules of a project in the order they run, what they name, and whether the reader makes and changes them.</summary>
/// <param name="IsPaused">Whether the Rules wait, the project being completed.</param>
public sealed record ProjectRules(long ProjectId, string ProjectName, bool CanChange, bool IsPaused, RuleChoices Choices, IReadOnlyList<RuleView> Rules)
{
    /// <summary>What the conditions of the Rules name, as far as the reader may see it.</summary>
    public SearchNames ConditionNames { get; init; } = new([]);

    /// <summary>The Rules of <paramref name="project" />.</summary>
    public static ProjectRules From(Project project, ProjectRulesReadout readout) =>
        new(project.Id, project.Name, readout.CanChange, project.IsCompleted, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };

    /// <summary>The Rules of <paramref name="template" />, for the project that will be made from it.</summary>
    public static ProjectRules From(ProjectTemplate template, ProjectRulesReadout readout) =>
        new(ProjectTemplate.NEW_PROJECT_ID, template.Name, readout.CanChange, IsPaused: false, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };
}
