using Hasana.Domain.People;

namespace Hasana.Infrastructure.Teams;

/// <summary>Makes a person's team memberships and workspace admin standing follow the sign-in provider's groups.</summary>
internal interface IGroupMemberships
{
    /// <summary>Records <paramref name="groups" /> as seen, then sets <paramref name="person" />'s memberships and workspace admin standing from the group mappings.</summary>
    Task FollowAsync(Person person, IReadOnlyList<string> groups, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="groups" /> as seen without changing anyone's memberships.</summary>
    Task RecordSeenAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken);
}
