using System.Collections.Concurrent;
using Hasana.Domain.Extensions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Primitives;

namespace Hasana.Server.Apis.Tests;

/// <summary>The test that the code running now works for, on a server every test shares.</summary>
internal sealed class CallingTest : IDisposable
{
    /// <summary>The header that names the test a request comes from.</summary>
    public const string HEADER = "X-Hasana-Test";

    private static readonly ConcurrentDictionary<string, CallingTest> RUNNING = new();
    private static readonly AsyncLocal<CallingTest?> CURRENT = new();
    private static long _count;

    /// <summary>The test being worked for; null when a request or a worker names none.</summary>
    public static CallingTest? Current => CURRENT.Value;

    public string Key { get; } = Interlocked.Increment(ref _count).ToInvariantString();

    public OutsideWorld World { get; }

    /// <summary>The rows the test and the server working for it added.</summary>
    public OwnRows Rows { get; }

    /// <summary>The processes of PostgreSQL that serve the connections open for the test.</summary>
    public ConcurrentDictionary<int, bool> Connections { get; } = new();

    /// <summary>What sees each statement the server sends for the test.</summary>
    public ConcurrentQueue<DbCommandInterceptor> Interceptors { get; } = new();

    /// <summary>The settings with another value for this test than for the server.</summary>
    public ConcurrentDictionary<string, string> Settings { get; } = new();

    public Reading Reading { get; }

    public CallingTest(OutsideWorld world, Reading reading, OwnRows rows)
    {
        World = world;
        Reading = reading;
        Rows = rows;
        RUNNING[Key] = this;
    }

    /// <summary>The test that <paramref name="request" /> comes from.</summary>
    public static CallingTest? Of(HttpRequestMessage request) =>
        request.Headers.TryGetValues(HEADER, out IEnumerable<string>? values) ? RUNNING.GetValueOrDefault(values.Single()) : null;

    /// <summary>Names this test as the one that the calling code works for from now on.</summary>
    public void Enter()
    {
        CURRENT.Value = this;
        if (Reading == Reading.Own)
            OwnRows.ReadAlone();
    }

    /// <summary>Runs <paramref name="work" /> for this test.</summary>
    public async Task RunAsync(Func<Task> work)
    {
        Enter();
        await work();
    }

    public void Dispose() => RUNNING.TryRemove(Key, out _);

    /// <summary>Has the server handle every request for the test that its header names.</summary>
    internal sealed class Filter(Func<OutsideWorld> world) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((http, following) =>
            {
                CURRENT.Value = http.Request.Headers.TryGetValue(HEADER, out StringValues key) ? RUNNING.GetValueOrDefault(key.ToString()) : null;
                if (Current is { Reading: Reading.Own })
                    OwnRows.ReadAlone();

                http.Connection.RemoteIpAddress = world().VisitorAddress;
                return following(http);
            });
            next(app);
        };
    }

    /// <summary>Names the test on every request it sends.</summary>
    internal sealed class Handler(CallingTest test) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.Headers.Remove(HEADER);
            request.Headers.Add(HEADER, test.Key);
            return base.SendAsync(request, cancellationToken);
        }
    }

    /// <summary>Sends each request to the service that <paramref name="service" /> finds for the test it is sent for.</summary>
    internal sealed class ServiceHandler(Func<HttpMessageHandler> service) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using HttpMessageInvoker invoker = new(service(), false);
            return await invoker.SendAsync(request, cancellationToken);
        }
    }
}
