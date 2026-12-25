using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;

namespace Hasana.Application.Agents;

/// <summary>What an agent reads of a project template besides its detail: the description as an agent reads it, its review rules and its parts.</summary>
public sealed record AgentProjectTemplateReadout(string Description, ProjectReviewRules ReviewRules, ProjectTemplateParts Parts);
