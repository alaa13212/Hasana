using Hasana.Application.Search;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Teams;

namespace Hasana.Application.Rules;

/// <summary>The Rules of a project, a project template or an Intake in the order they run, and what they name.</summary>
/// <param name="ProjectName">The name of the project or template, or of the team whose Intake it is.</param>
/// <param name="IsPaused">Whether the Rules wait, the project being completed.</param>
public sealed record ProjectRules(long ProjectId, string ProjectName, bool CanChange, bool IsPaused, RuleChoices Choices, IReadOnlyList<RuleView> Rules)
{
    /// <summary>The id of the team whose Intake the Rules belong to; null for a project or template.</summary>
    public long? TeamId { get; init; }

    /// <summary>What the conditions of the Rules name, as far as the reader may see it.</summary>
    public SearchNames ConditionNames { get; init; } = new([]);

    /// <summary>The Rules of <paramref name="project" />.</summary>
    public static ProjectRules From(Project project, ProjectRulesReadout readout) =>
        new(project.Id, project.Name, readout.CanChange, project.IsCompleted, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };

    /// <summary>The Rules of the Intake of <paramref name="team" />.</summary>
    public static ProjectRules From(Team team, ProjectRulesReadout readout) =>
        new(0, team.Name, readout.CanChange, IsPaused: false, readout.Choices, readout.Rules) { TeamId = team.Id, ConditionNames = readout.ConditionNames };

    /// <summary>The Rules of <paramref name="template" />, for the project that will be made from it.</summary>
    public static ProjectRules From(ProjectTemplate template, ProjectRulesReadout readout) =>
        new(ProjectTemplate.NEW_PROJECT_ID, template.Name, readout.CanChange, IsPaused: false, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };
}
