using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What the things some Rules cannot use are or were called, as far as someone may know: <paramref name="Things" /> by kind and id, and <paramref name="Roles" /> by project and id.</summary>
/// <param name="FieldNames">The Custom fields that conditions of Rules of Intakes ask for by name and whose names they may know, by the id of the Rule.</param>
internal sealed record GoneNames(IReadOnlyDictionary<(RuleThing Thing, long Id), string> Things, IReadOnlyDictionary<(long ProjectId, long RoleId), string> Roles, ILookup<long, NamedField> FieldNames)
{
    public static readonly GoneNames NONE = new(new Dictionary<(RuleThing, long), string>(), new Dictionary<(long, long), string>(), Array.Empty<NamedField>().ToLookup(_ => 0L));

    /// <summary>What the thing <paramref name="use" /> of <paramref name="rule" /> names is or was called, a Template role as it was when the Rule's own project was made; null for unknown.</summary>
    public string? NameOf(Rule rule, RuleUse use) => use switch
    {
        { WrittenField: { } field } => FieldNames[rule.Id].Contains(field) ? use.WrittenName : null,
        { Part.Thing: RuleThing.Role } => Roles.GetValueOrDefault((use.Holder.ProjectId ?? 0, use.Part.Id)),
        _ => Things.GetValueOrDefault((use.Part.Thing, use.Part.Id)),
    };
}
