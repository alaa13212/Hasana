namespace Hasana.Infrastructure.Import;

/// <summary>Why what was asked of Asana was not read.</summary>
internal enum AsanaFault
{
    /// <summary>The rate limit is reached.</summary>
    Limited,

    /// <summary>The token is refused.</summary>
    TokenRefused,

    /// <summary>The token may not have it, it is gone, it is a file at an address Hasana refuses to download from, or it is a photo that did not download.</summary>
    Unavailable,

    /// <summary>The plan of the Asana workspace does not offer it.</summary>
    NotInPlan,

    /// <summary>Asana could not take the request as asked.</summary>
    Rejected,

    /// <summary>No usable answer came.</summary>
    Unreachable,
}
