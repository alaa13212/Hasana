using System.Collections.Concurrent;
using Hasana.Application.LiveUpdates;
using Hasana.Server.Apis.LiveUpdates;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;

namespace Hasana.Server.Apis.Tests;

/// <summary>Makes a server's hub fail or answer slowly when asked for a list, or let everyone watch any task and project, and tells what the hub has for each connection.</summary>
internal sealed class HubTrouble
{
    private readonly ConcurrentDictionary<string, ConcurrentDictionary<string, byte>> _groups = new();
    private int _asked;
    private int _opened;
    private volatile string? _last;

    /// <summary>Runs before the hub reads the rights to a list, which fails when this does; given how many lists were asked for before.</summary>
    public Func<int, Task> OnList { get; set; } = _ => Task.CompletedTask;

    /// <summary>Whether everyone may watch every task and project, those that do not exist too.</summary>
    public bool IsEveryItemReadable { get; init; }

    /// <summary>How many lists the hub was asked for.</summary>
    public int Asked => _asked;

    /// <summary>How many connections were opened.</summary>
    public int Opened => _opened;

    /// <summary>The groups that the connection opened last is in, while it is open; the server takes a while to notice that an earlier one broke.</summary>
    public IReadOnlyList<string> Joined => _last is { } last && _groups.TryGetValue(last, out ConcurrentDictionary<string, byte>? groups) ? groups.Keys.Order().ToList() : [];

    /// <summary>Configures a server whose hub this troubles.</summary>
    public void Configure(IWebHostBuilder builder)
    {
        HasanaServer.WebOnly(builder);
        builder.ConfigureTestServices(services =>
        {
            Type rights = services.Last(service => service.ServiceType == typeof(IWatchRights)).ImplementationType!;
            services.Replace(ServiceDescriptor.Scoped<IWatchRights>(provider => new TroubledRights((IWatchRights)ActivatorUtilities.CreateInstance(provider, rights), this)));
            services.Replace(ServiceDescriptor.Singleton<HubLifetimeManager<ChangesHub>>(provider => new WatchedGroups(provider.GetRequiredService<ILogger<DefaultHubLifetimeManager<ChangesHub>>>(), this)));
        });
    }

    private sealed class TroubledRights(IWatchRights rights, HubTrouble trouble) : IWatchRights
    {
        public Task RequireTaskAsync(long taskId, CancellationToken cancellationToken) => trouble.IsEveryItemReadable ? Task.CompletedTask : rights.RequireTaskAsync(taskId, cancellationToken);

        public Task RequireProjectAsync(long projectId, CancellationToken cancellationToken) => trouble.IsEveryItemReadable ? Task.CompletedTask : rights.RequireProjectAsync(projectId, cancellationToken);

        public async Task<IReadOnlySet<LiveItem>> WatchableAmongAsync(IReadOnlyCollection<LiveItem> items, CancellationToken cancellationToken)
        {
            await trouble.OnList(Interlocked.Increment(ref trouble._asked) - 1);
            return trouble.IsEveryItemReadable ? items.ToHashSet() : await rights.WatchableAmongAsync(items, cancellationToken);
        }
    }

    private sealed class WatchedGroups(ILogger<DefaultHubLifetimeManager<ChangesHub>> logger, HubTrouble trouble) : DefaultHubLifetimeManager<ChangesHub>(logger)
    {
        public override Task OnConnectedAsync(HubConnectionContext connection)
        {
            Interlocked.Increment(ref trouble._opened);
            trouble._groups[connection.ConnectionId] = new ConcurrentDictionary<string, byte>();
            trouble._last = connection.ConnectionId;
            return base.OnConnectedAsync(connection);
        }

        public override Task OnDisconnectedAsync(HubConnectionContext connection)
        {
            trouble._groups.TryRemove(connection.ConnectionId, out _);
            return base.OnDisconnectedAsync(connection);
        }

        public override Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            if (trouble._groups.TryGetValue(connectionId, out ConcurrentDictionary<string, byte>? groups))
                groups[groupName] = 0;

            return base.AddToGroupAsync(connectionId, groupName, cancellationToken);
        }

        public override Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default)
        {
            if (trouble._groups.TryGetValue(connectionId, out ConcurrentDictionary<string, byte>? groups))
                groups.TryRemove(groupName, out _);

            return base.RemoveFromGroupAsync(connectionId, groupName, cancellationToken);
        }
    }
}
