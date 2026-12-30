using Hasana.Application.Refusals;
using Hasana.RemoteService;

namespace Hasana.Application.TeamSources;

/// <summary>The workspace's Team source and its group mappings; every call refuses anyone but a workspace admin with <see cref="Refusal.NotWorkspaceAdmin" />.</summary>
[RemoteService]
public interface ITeamSourceService
{
    /// <summary>The Team source, the group mappings, the groups seen at recent sign-ins and not yet mapped, and the teams with no members.</summary>
    Task<TeamSourceSettings> GetAsync(CancellationToken cancellationToken);

    /// <summary>
    ///     Makes the source of team memberships and roles <paramref name="change" />'s and lists the switch in the change list. Switching to the provider's groups refuses with
    ///     <see cref="Refusal.NoSignInProvider" /> while none is connected, <see cref="Refusal.OwnDomainNotAllowed" /> while it may not sign in the admin asking, <see cref="Refusal.NoAdminGroupMapped" />
    ///     while no group is mapped to workspace admin, and <see cref="Refusal.NotInAdminGroup" /> unless the admin's last sign-in through the provider brought a group mapped to it now.
    /// </summary>
    Task<TeamSourceSettings> SwitchAsync(TeamSourceSwitch change, CancellationToken cancellationToken);

    /// <summary>
    ///     Maps a group to a role in a team, or to workspace admin, replacing the role an earlier mapping of the group to
    ///     that team gave, and lists the change in the change list.
    /// </summary>
    Task<TeamSourceSettings> MapGroupAsync(GroupMappingForm form, CancellationToken cancellationToken);

    /// <summary>Removes a group mapping and lists the change; refuses with <see cref="Refusal.UnknownGroupMapping" />.</summary>
    Task<TeamSourceSettings> UnmapGroupAsync(long mappingId, CancellationToken cancellationToken);
}
