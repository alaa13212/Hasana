using Hasana.Domain.Search;

namespace Hasana.Infrastructure.Mentions;

/// <summary>An item a typed name may mean, with how well its name matches.</summary>
internal sealed record RankedCandidate<T> where T : NamedCandidate
{
    public required T Item { get; init; }

    public required NameMatch Match { get; init; }
}
