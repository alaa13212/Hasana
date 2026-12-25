using Hasana.Application.Rules;

namespace Hasana.Infrastructure.ProjectTemplates;

/// <summary>Keeps the names of projects out of the names of Rules in project templates.</summary>
internal interface ITemplateRuleNames
{
    /// <summary>
    ///     Puts general words in the names of <paramref name="rules" /> in place of the name of each project, and of its sections, that is not Public and that the conditions, actions or comments of
    ///     the same Rule name.
    /// </summary>
    Task HideProjectsAsync(IReadOnlyCollection<RuleForm> rules, CancellationToken cancellationToken);
}
