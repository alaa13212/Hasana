using Hasana.Domain.Rules;

namespace Hasana.Infrastructure.Rules;

/// <summary>What the things some Rules cannot use are or were called, as far as someone may know: <paramref name="Things" /> by kind and id, and <paramref name="Roles" /> by project and id.</summary>
internal sealed record GoneNames(IReadOnlyDictionary<(RuleThing Thing, long Id), string> Things, IReadOnlyDictionary<(long ProjectId, long RoleId), string> Roles)
{
    public static readonly GoneNames NONE = new(new Dictionary<(RuleThing, long), string>(), new Dictionary<(long, long), string>());

    /// <summary>What the thing <paramref name="use" /> names is or was called, a Template role as it was when the Rule's own project was made; null for unknown.</summary>
    public string? NameOf(RuleUse use) => use.Part.Thing == RuleThing.Role ? Roles.GetValueOrDefault((use.Holder.ProjectId ?? 0, use.Part.Id)) : Things.GetValueOrDefault((use.Part.Thing, use.Part.Id));
}
