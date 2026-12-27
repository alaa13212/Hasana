using Hasana.Application.Search;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Teams;

namespace Hasana.Application.Rules;

/// <summary>The Rules of a project, a project template, an Intake or a person's My Tasks in the order they run, and what they name; those of a template belong to the project to be made.</summary>
/// <param name="HolderName">The name of the project or template, or of the team or person whose Intake or My Tasks it is.</param>
/// <param name="IsPaused">Whether the Rules wait, the project being completed.</param>
public sealed record ProjectRules(RuleHolder Holder, string HolderName, bool CanChange, bool IsPaused, RuleChoices Choices, IReadOnlyList<RuleView> Rules)
{
    /// <summary>What the conditions of the Rules name, as far as the reader may see it.</summary>
    public SearchNames ConditionNames { get; init; } = new([]);

    /// <summary>The Rules of <paramref name="project" />.</summary>
    public static ProjectRules From(Project project, ProjectRulesReadout readout) =>
        new(RuleHolder.OfProject(project.Id), project.Name, readout.CanChange, project.IsCompleted, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };

    /// <summary>The Rules of the Intake of <paramref name="team" />.</summary>
    public static ProjectRules From(Team team, ProjectRulesReadout readout) =>
        new(RuleHolder.OfIntake(team.Id), team.Name, readout.CanChange, IsPaused: false, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };

    /// <summary>The Rules of <paramref name="person" />, who reads them, on their own My Tasks.</summary>
    public static ProjectRules From(Person person, ProjectRulesReadout readout) =>
        new(RuleHolder.OfPerson(person.Id), person.Name, readout.CanChange, IsPaused: false, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };

    /// <summary>The Rules of <paramref name="template" />, for the project that will be made from it.</summary>
    public static ProjectRules From(ProjectTemplate template, ProjectRulesReadout readout) =>
        new(RuleHolder.OfProject(ProjectTemplate.NEW_PROJECT_ID), template.Name, readout.CanChange, IsPaused: false, readout.Choices, readout.Rules) { ConditionNames = readout.ConditionNames };

    /// <summary>These with <paramref name="rules" /> as the Rules, in the order they run.</summary>
    public ProjectRules Holding(IReadOnlyList<RuleView> rules) => this with { Rules = rules };

    /// <summary>These with <paramref name="choices" /> for one of them to be changed with.</summary>
    public ProjectRules WithChoices(RuleChoices choices) => this with { Choices = choices };
}
