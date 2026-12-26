using System.Net;
using System.Text;
using Hasana.Application.DependencyInjection;
using Hasana.RemoteService;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Tests;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>A browser that stores what a person reads, as the Blazor client does, with its databases in memory.</summary>
internal sealed class TestDevice : IAsyncDisposable
{
    private readonly StubBrowserCopies _copies = new();
    private readonly ServiceProvider _services;
    private readonly AsyncServiceScope _scope;

    public IDeviceStore Store => Api<IDeviceStore>();

    /// <summary>A device whose browser holds <paramref name="cookies" />, on the clock of <paramref name="session" />.</summary>
    public TestDevice(HasanaSession session, CookieContainer cookies)
    {
        ServiceCollection services = new();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(session.Clock);
        services.AddSingleton(session.CreateDefaultClient(new CookieContainerHandler(cookies)));
        services.AddApplicationClient();
        services.AddServerClient();
        services.AddSingleton<IBrowserCopies>(_copies);
        services.AddSingleton<IBrowserOffline, StubBrowserOffline>();
        services.AddSingleton<IBrowserStorage, StubBrowserStorage>();
        services.AddSingleton<IBrowserBranding, StubBrowserBranding>();
        services.AddSingleton<IChangeFeed, StubChangeFeed>();
        _services = services.BuildServiceProvider();
        _scope = _services.CreateAsyncScope();
    }

    /// <summary>A service as the pages of this device call it.</summary>
    public T Api<T>() where T : notnull => _scope.ServiceProvider.GetRequiredService<T>();

    /// <summary>The routes of the stored lists that hold <paramref name="text" />, in order.</summary>
    public IReadOnlyList<string> ListsHolding(string text) => RoutesOf(ReadsHolding(text).Where(read => read.About is null));

    /// <summary>The routes of the stored copies about a project or a task that hold <paramref name="text" />, in order.</summary>
    public IReadOnlyList<string> ItemsHolding(string text) => RoutesOf(ReadsHolding(text).Where(read => read.About is not null));

    /// <summary>Whether the answer of <paramref name="route" /> about <paramref name="id" /> is stored.</summary>
    public bool Holds(string route, long id) => _copies.Answers.ContainsKey(StoredRead.Find(route, [RemoteJson.ToElement(id)])!.Key);

    public async ValueTask DisposeAsync()
    {
        await _scope.DisposeAsync();
        await _services.DisposeAsync();
    }

    private static List<string> RoutesOf(IEnumerable<StoredRead> reads) => reads.Select(read => read.Route).Distinct().Order(StringComparer.Ordinal).ToList();

    private IEnumerable<StoredRead> ReadsHolding(string text) =>
        _copies.Answers.Where(copy => Encoding.UTF8.GetString(copy.Value).Contains(text, StringComparison.Ordinal)).Select(copy => StoredRead.Parse(copy.Key)).OfType<StoredRead>();
}
