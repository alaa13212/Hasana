using Hasana.Application.Refusals;
using Hasana.Domain.GitHub;
using Hasana.Infrastructure.GitHub;

namespace Hasana.Infrastructure.Reviews;

/// <summary>What GitHub said of the pull requests a request for approval names, by where they are.</summary>
internal sealed class PullRequestReads
{
    public static readonly PullRequestReads NONE = new(new Dictionary<PullRequestAddress, PullRequestRead>());

    private readonly IReadOnlyDictionary<PullRequestAddress, PullRequestRead> _reads;

    private PullRequestReads(IReadOnlyDictionary<PullRequestAddress, PullRequestRead> reads)
    {
        _reads = reads;
    }

    /// <summary>What GitHub said of a linked pull request; null when it was not asked.</summary>
    public PullRequestRead? Find(PullRequest pull) => _reads.GetValueOrDefault(AddressOf(pull));

    /// <summary>What GitHub says of the pull request at <paramref name="address" />; refused when it told nothing of it.</summary>
    public PullRequestSnapshot SnapshotOf(PullRequestAddress address) => _reads.GetValueOrDefault(address)?.Snapshot ?? throw new RefusedException(Refusal.UnknownPullRequest);

    /// <summary>The answers about pull requests to link, and about those linked already.</summary>
    public static PullRequestReads From(IReadOnlyDictionary<PullRequestAddress, PullRequestSnapshot> toLink, IEnumerable<(PullRequest Pull, PullRequestRead Read)> linked)
    {
        Dictionary<PullRequestAddress, PullRequestRead> reads = toLink.ToDictionary(read => read.Key, read => new PullRequestRead(read.Value));
        foreach ((PullRequest pull, PullRequestRead read) in linked)
            reads.TryAdd(AddressOf(pull), read);

        return new PullRequestReads(reads);
    }

    private static PullRequestAddress AddressOf(PullRequest pull) => new(pull.Owner, pull.Repository, pull.Number);
}
