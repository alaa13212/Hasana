using Hasana.Application.Rules;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>What a Rule of <paramref name="Template" />, read with its setup, is to do, and what it does now; null for a new Rule.</summary>
internal readonly record struct TemplateRuleCheck(ProjectTemplate Template, RuleForm Form, RuleForm? Saved);
