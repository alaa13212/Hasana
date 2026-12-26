using Hasana.Server.Apis.LiveUpdates;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>Sends the live updates of a test to its own connections alone, as those of an install, such as the one of the project list, name no row.</summary>
internal sealed class OwnGroups(ILogger<DefaultHubLifetimeManager<ChangesHub>> logger) : DefaultHubLifetimeManager<ChangesHub>(logger)
{
    public override Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => base.AddToGroupAsync(connectionId, NameOf(groupName), cancellationToken);

    public override Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => base.RemoveFromGroupAsync(connectionId, NameOf(groupName), cancellationToken);

    public override Task SendGroupAsync(string groupName, string methodName, object?[] args, CancellationToken cancellationToken = default) => base.SendGroupAsync(NameOf(groupName), methodName, args, cancellationToken);

    public override Task SendGroupsAsync(IReadOnlyList<string> groupNames, string methodName, object?[] args, CancellationToken cancellationToken = default) =>
        base.SendGroupsAsync([.. groupNames.Select(NameOf)], methodName, args, cancellationToken);

    private static string NameOf(string group) => $"{CallingTest.Current?.Rows.Key}:{group}";
}
