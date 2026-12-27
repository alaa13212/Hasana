using Hasana.Domain.People;
using Hasana.Domain.SignIn;

namespace Hasana.Application.SignIn;

/// <summary>The sign-in a session, or an agent connection allowed from it, came from, at the <see cref="Person.SessionVersion" /> its person had then, which its re-checks test.</summary>
/// <param name="ProviderRefreshToken">The sign-in provider's refresh token held for the re-checks, or null when none is.</param>
/// <param name="GroupsReadAt">When the provider's groups the person's roles were last set from were read, or null when they never were.</param>
public readonly record struct SessionSignIn(SignInMethod Method, int Version, ProviderRefreshToken? ProviderRefreshToken = null, DateTimeOffset? GroupsReadAt = null)
{
    /// <summary>How long a session goes on after its person's groups were last read, while the provider's groups are the Team source.</summary>
    public static readonly TimeSpan GROUPS_LIFETIME = TimeSpan.FromHours(24);

    /// <summary>Whether the sign-in was made through the sign-in provider.</summary>
    public bool IsFromProvider => Method == SignInMethod.Provider || ProviderRefreshToken is not null;

    /// <summary>Whether the person's groups were read less than <see cref="GROUPS_LIFETIME" /> before <paramref name="now" />.</summary>
    public bool HasCurrentGroups(DateTimeOffset now) => now < GroupsReadAt + GROUPS_LIFETIME;

    /// <summary><paramref name="due" />, or the end of <see cref="GROUPS_LIFETIME" /> when that comes sooner.</summary>
    public DateTimeOffset NoLaterThanGroups(DateTimeOffset due) => GroupsReadAt + GROUPS_LIFETIME is { } end && end < due ? end : due;
}
