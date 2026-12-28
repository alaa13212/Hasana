using System.Text.Json.Nodes;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Import;

/// <summary>Whom an Asana portfolio or goal is shared with: its owner, null for none, and the others.</summary>
internal sealed record AsanaShares(AsanaShare? Owner, IReadOnlyList<AsanaShare> Others)
{
    /// <summary>The people among them, the owner first.</summary>
    public IReadOnlyList<AsanaPerson> People => (Owner is { } owner ? Others.Prepend(owner) : Others).Where(share => !share.IsTeam).Select(share => share.Member).ToList();

    /// <summary>The shares <paramref name="memberships" /> of the portfolio or goal <paramref name="record" /> give, or, when Asana did not share those, the users the record lists.</summary>
    public static AsanaShares Of(JsonObject record, JsonNode? memberships)
    {
        AsanaShare? owner = AsanaShare.OfOwner(record);
        if (memberships.RecordsOf().Any(membership => membership["member"].GidOf() == owner?.Member.Gid && AsanaShare.Of(membership) is null))
            owner = null;

        IEnumerable<AsanaShare?> listed = memberships?.RecordsOf().Select(AsanaShare.Of) ?? (record["members"] ?? record["followers"]).RecordsOf().Select(AsanaShare.OfListed);
        return new AsanaShares(owner, listed.OfType<AsanaShare>().Where(share => share.Member.Gid != owner?.Member.Gid).DistinctBy(share => share.Member.Gid).ToList());
    }
}
