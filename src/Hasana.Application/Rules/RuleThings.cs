using Hasana.Application.Filtering;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>The things the conditions of Rules name.</summary>
public static class RuleThings
{
    /// <summary>The kind of thing that values of <paramref name="type" /> name by id; null for values that name none.</summary>
    public static RuleThing? NamedBy(FilterValueType type) => type switch
    {
        FilterValueType.Person => RuleThing.Person,
        FilterValueType.Team => RuleThing.Team,
        FilterValueType.Project => RuleThing.Project,
        FilterValueType.Section => RuleThing.Section,
        FilterValueType.Tag => RuleThing.Tag,
        FilterValueType.Task => RuleThing.Task,
        FilterValueType.Form => RuleThing.Form,
        _ => null,
    };
}
