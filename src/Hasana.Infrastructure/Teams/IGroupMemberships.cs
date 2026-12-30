using Hasana.Application.Refusals;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Teams;

/// <summary>Makes a person's team memberships and workspace admin standing follow the sign-in provider's groups.</summary>
internal interface IGroupMemberships
{
    /// <summary>
    ///     Records <paramref name="groups" /> as seen, then sets <paramref name="person" />'s memberships and workspace admin standing
    ///     from the group mappings; refuses with <see cref="Refusal.PersonDeactivated" /> when the person is no longer active.
    /// </summary>
    Task FollowAsync(Person person, IReadOnlyList<string> groups, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="groups" /> as seen without changing anyone's memberships.</summary>
    Task RecordSeenAsync(IReadOnlyList<string> groups, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="groups" />, null for none sent, as what the last provider sign-in of <paramref name="person" /> brought, while they are linked to the account that signed in.</summary>
    Task RecordLastAsync(Person person, IReadOnlyList<string>? groups, CancellationToken cancellationToken);
}
