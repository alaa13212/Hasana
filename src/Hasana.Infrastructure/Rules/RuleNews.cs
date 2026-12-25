using Hasana.Domain.Projects;
using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What the caller did to a Rule, told with the Rule as it is after, or as it was for one that is deleted.</summary>
internal readonly record struct RuleNews(Rule Rule, ProjectActivityKind Kind)
{
    /// <summary>What the Rule was called before; null when its name stayed.</summary>
    public string? NameBefore { get; init; }
}
