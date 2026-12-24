namespace Hasana.Infrastructure.MyWork;

/// <summary>Who came to be asked to act for teams, and who stopped, between two readings of it.</summary>
internal sealed class Rerouting
{
    /// <summary>The people who came to be asked to act for each team that changed that of; empty for one that only lost some.</summary>
    private readonly Dictionary<long, long[]> _joined = [];

    public long[] TeamIds => _joined.Keys.ToArray();

    /// <summary>The people who came to be asked for one of the teams or stopped.</summary>
    public HashSet<long> PersonIds { get; } = [];

    /// <summary>The rerouting from <paramref name="before" /> to <paramref name="after" />, which holds each team of the former.</summary>
    public Rerouting(IReadOnlyDictionary<long, long[]> before, IReadOnlyDictionary<long, long[]> after)
    {
        foreach ((long teamId, long[] routers) in before)
        {
            long[] joined = after[teamId].Except(routers).ToArray();
            long[] left = routers.Except(after[teamId]).ToArray();
            if (joined.Length == 0 && left.Length == 0)
                continue;

            _joined[teamId] = joined;
            PersonIds.UnionWith(joined.Concat(left));
        }
    }

    /// <summary>The people who came to be asked to act for the team with <paramref name="teamId" />.</summary>
    public IReadOnlyList<long> JoinedIn(long? teamId) => teamId is { } id ? _joined.GetValueOrDefault(id, []) : [];
}
