using Hasana.Application.Rules;
using Hasana.Domain.ProjectTemplates;
using Hasana.Domain.Rules;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Rules;

/// <summary>Finds what Rules name and cannot use.</summary>
internal interface IRuleFaults
{
    /// <summary>
    ///     The faults of each of <paramref name="rules" />, read with their actions and seats, in the order of their steps. A deleted project or task and what a project of others lost
    ///     are named only when <paramref name="reader" /> may read them, never for null.
    /// </summary>
    Task<IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>>> ReadAsync(IReadOnlyCollection<Rule> rules, ReadScope? reader, CancellationToken cancellationToken);

    /// <summary>As <see cref="ReadAsync" /> for the Rules in <paramref name="template" />, read with its setup.</summary>
    Task<IReadOnlyDictionary<Rule, IReadOnlyList<RuleFault>>> ReadInTemplateAsync(ProjectTemplate template, IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken);

    /// <summary>What there is to find in <paramref name="rule" />, read with its actions and seats; a removed section that can still be put back counts as there.</summary>
    Task<RuleFindings> FindAsync(Rule rule, CancellationToken cancellationToken);

    /// <summary>As <see cref="FindAsync(Rule, CancellationToken)" />, for each of <paramref name="rules" />.</summary>
    Task<IReadOnlyDictionary<Rule, RuleFindings>> FindAsync(IReadOnlyCollection<Rule> rules, CancellationToken cancellationToken);
}
