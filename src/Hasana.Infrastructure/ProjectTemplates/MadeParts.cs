namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>What the parts of a project template could not bring whole into a new project, by the names of the Forms, the Rules and the Task templates.</summary>
internal sealed record MadeParts(IReadOnlyList<string> FormsWithoutTeam, IReadOnlyList<string> RulesToFix, IReadOnlyList<string> PartialTaskTemplates);
