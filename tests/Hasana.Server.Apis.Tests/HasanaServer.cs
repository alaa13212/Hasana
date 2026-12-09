using System.Net;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Email;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>The real Hasana server in-process against a test database, with the clock under the test's control.</summary>
/// <param name="configure">Install configuration and test services for this server, such as its process role.</param>
public sealed class HasanaServer(string connectionString, Action<IWebHostBuilder>? configure = null) : WebApplicationFactory<Program>
{
    /// <summary>The time every server's clock starts at.</summary>
    public static readonly DateTimeOffset START = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Clock { get; } = new(START);

    public static async Task<HasanaServer> StartAsync(PostgresContainer postgres) => new(await postgres.CreateDatabaseAsync());

    /// <summary>An Application interface called through the HTTP API, exactly as the Blazor client calls it.</summary>
    public T Api<T>() where T : notnull => Api<T>(CreateClient());

    /// <summary>
    ///     An Application interface called through the HTTP API from a browser holding <paramref name="cookies" />, so
    ///     calls through every interface made with the same cookies share one session, on this server or another.
    /// </summary>
    public T Api<T>(CookieContainer cookies) where T : notnull => Api<T>(CreateDefaultClient(new CookieContainerHandler(cookies)));

    /// <summary>Configuration for a server in <paramref name="role" /> that runs <see cref="Greeting" /> jobs into <paramref name="inbox" />.</summary>
    internal static Action<IWebHostBuilder> Greeting(ProcessRole role, GreetingInbox inbox) => builder =>
    {
        builder.UseSetting(InstallConfiguration.ROLE_KEY, role.ToString());
        builder.ConfigureTestServices(services => services.AddSingleton(inbox).AddJob<Greeting, GreetingHandler>());
    };

    /// <summary>Configuration for a server whose install sends email, into <paramref name="outbox" />.</summary>
    internal static Action<IWebHostBuilder> Email(Outbox outbox) => builder =>
    {
        builder.UseSetting("Hasana:Email:PublicUrl", Outbox.PUBLIC_URL);
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(outbox));
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Hasana", connectionString);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        configure?.Invoke(builder);
    }

    private static T Api<T>(HttpClient client) where T : notnull
    {
        ServiceCollection services = new();
        services.AddSingleton(client);
        services.AddApplicationClient();
        return services.BuildServiceProvider().GetRequiredService<T>();
    }
}
