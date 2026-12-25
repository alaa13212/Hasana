namespace Hasana.Infrastructure.Inbox;

/// <summary>What a message may not name: the ids of the Inbox items about work that not everyone in the workspace may read, and of the Rules of such projects.</summary>
internal sealed record PrivateNames(IReadOnlySet<long> ItemIds, IReadOnlySet<long> RuleIds)
{
    /// <summary>Nothing: the reader sees every name they may read.</summary>
    public static readonly PrivateNames NONE = new(new HashSet<long>(), new HashSet<long>()) { IsEveryNameShown = true };

    /// <summary>Whether private work is named, in what a person wrote too.</summary>
    public bool IsEveryNameShown { get; private init; }
}
