using Hasana.Application.Refusals;
using Hasana.Application.Rules;
using Hasana.Domain.ProjectTemplates;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Reads and checks the Rules in project templates, each read with its setup.</summary>
internal interface ITemplateRules
{
    /// <summary>The Rules of <paramref name="template" /> in their order and what they name, as far as the caller may see it.</summary>
    Task<ProjectRules> ReadAsync(ProjectTemplate template, bool canChange, CancellationToken cancellationToken);

    /// <summary>Everything a Rule of <paramref name="template" /> can name, and what the one with <paramref name="partId" /> names.</summary>
    Task<RuleChoices> ReadChoicesAsync(ProjectTemplate template, long? partId, CancellationToken cancellationToken);

    /// <summary>What <paramref name="part" />, a Rule read with who saved it, does.</summary>
    RuleForm ContentOf(ProjectTemplatePart part);

    /// <summary>Whether <paramref name="part" />, a Rule, names the team with <paramref name="teamId" />.</summary>
    bool IsNamingTeam(ProjectTemplatePart part, long teamId, CancellationToken cancellationToken);

    /// <summary>
    ///     Refuses unless the Rule <paramref name="check" /> is of, complete, may do what it says: everything it names that it does not name now is there and the caller may use it.
    ///     <see cref="Refusal.IncompleteRule" /> and the rest are as saving a Rule of a project refuses.
    /// </summary>
    Task RequireKnownAsync(TemplateRuleCheck check, CancellationToken cancellationToken);
}
