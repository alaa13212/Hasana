namespace Hasana.Infrastructure.Import;

/// <summary>Why Asana did not give what was asked for.</summary>
internal enum AsanaFault
{
    /// <summary>The rate limit is reached.</summary>
    Limited,

    /// <summary>The token is refused.</summary>
    TokenRefused,

    /// <summary>The token may not have it, or it is gone.</summary>
    Unavailable,

    /// <summary>The plan of the Asana workspace does not offer it.</summary>
    NotInPlan,

    /// <summary>Asana could not take the request as asked.</summary>
    Rejected,

    /// <summary>No usable answer came.</summary>
    Unreachable,
}
