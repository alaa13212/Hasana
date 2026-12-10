using Hasana.Application.Refusals;
using Hasana.Application.TeamSources;
using Hasana.Domain.Teams;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="ITeamSourceService" /> whose settings the test sets and whose calls it records.</summary>
internal sealed class StubTeamSourceService : ITeamSourceService
{
    public TeamSourceSettings Settings { get; set; } = new(TeamSource.Hasana, true, [], [], []);

    /// <summary>What every call refuses with, or null to answer it.</summary>
    public Refusal? Refusal { get; set; }

    public List<TeamSource> Switches { get; } = new();

    /// <summary>Copies of the forms sent, as they were when sent.</summary>
    public List<GroupMappingForm> Mappings { get; } = new();

    public List<long> Removals { get; } = new();

    public Task<TeamSourceSettings> GetAsync(CancellationToken cancellationToken) => Answer();

    public Task<TeamSourceSettings> SwitchAsync(TeamSourceSwitch change, CancellationToken cancellationToken)
    {
        Switches.Add(change.Source);
        return Answer();
    }

    public Task<TeamSourceSettings> MapGroupAsync(GroupMappingForm form, CancellationToken cancellationToken)
    {
        Mappings.Add(new GroupMappingForm { Group = form.Group, IsWorkspaceAdmin = form.IsWorkspaceAdmin, TeamId = form.TeamId, Role = form.Role });
        return Answer();
    }

    public Task<TeamSourceSettings> UnmapGroupAsync(long mappingId, CancellationToken cancellationToken)
    {
        Removals.Add(mappingId);
        return Answer();
    }

    private Task<TeamSourceSettings> Answer() => Refusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(Settings);
}
