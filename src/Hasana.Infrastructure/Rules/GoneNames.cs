using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Rules;

/// <summary>What the things some Rules cannot use are or were called, as far as someone may know: <paramref name="Things" /> by kind and id, and <paramref name="Roles" /> by project and id.</summary>
/// <param name="FieldNames">The Custom fields that conditions of Rules of Intakes ask for by name, lower-cased, whose names they may know, by the id of the Rule.</param>
internal sealed record GoneNames(IReadOnlyDictionary<(RuleThing Thing, long Id), string> Things, IReadOnlyDictionary<(long ProjectId, long RoleId), string> Roles, IReadOnlySet<(long RuleId, string Name, CustomFieldKind Kind)> FieldNames)
{
    public static readonly GoneNames NONE = new(new Dictionary<(RuleThing, long), string>(), new Dictionary<(long, long), string>(), new HashSet<(long, string, CustomFieldKind)>());

    /// <summary>What the thing <paramref name="use" /> of <paramref name="rule" /> names is or was called, a Template role as it was when the Rule's own project was made; null for unknown.</summary>
    public string? NameOf(Rule rule, RuleUse use) => use switch
    {
        { WrittenName: { } name, WrittenKind: { } kind } => FieldNames.Contains((rule.Id, name.ToLowerInvariant(), kind)) ? name : null,
        { Part.Thing: RuleThing.Role } => Roles.GetValueOrDefault((use.Holder.ProjectId ?? 0, use.Part.Id)),
        _ => Things.GetValueOrDefault((use.Part.Thing, use.Part.Id)),
    };
}
