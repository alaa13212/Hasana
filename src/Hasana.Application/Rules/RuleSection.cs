using System.Linq.Expressions;
using Hasana.Domain.Projects;

namespace Hasana.Application.Rules;

/// <summary>A section a project's Rules may name.</summary>
public sealed record RuleSection(long Id, string Name)
{
    /// <summary>The section as the database reads it.</summary>
    public static readonly Expression<Func<Section, RuleSection>> FROM_SECTION = section => new RuleSection(section.Id, section.Name);
}
