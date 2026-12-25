namespace Hasana.Application.Teams;

/// <summary>A Rule of a project template that names a team.</summary>
public sealed record TeamRuleInTemplate(string Name, string ProjectTemplateName);
