namespace Hasana.Domain.Teams;

/// <summary>Where a workspace's team memberships and roles come from; one per workspace.</summary>
public enum TeamSource
{
    /// <summary>Workspace admins and leads manage memberships in Hasana.</summary>
    Hasana,

    /// <summary>Memberships follow the sign-in provider's groups through the group mappings, at every sign-in and re-check.</summary>
    ProviderGroups,
}
