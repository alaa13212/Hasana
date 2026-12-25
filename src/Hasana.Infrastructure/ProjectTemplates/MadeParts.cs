namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>What the parts of a project template could not bring whole into a new project, by the names of the Forms, the Rules and the Task templates.</summary>
/// <param name="Ids">What everything of the template is called in the project, the Forms too.</param>
internal sealed record MadeParts(SetupIds Ids, IReadOnlyList<string> FormsWithoutTeam, IReadOnlyList<string> RulesToFix, IReadOnlyList<string> PartialTaskTemplates);
