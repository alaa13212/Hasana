using Hasana.Application.DependencyInjection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>The real Hasana server in-process against a test database, with the clock under the test's control.</summary>
/// <param name="configure">Install configuration and test services for this server, such as its process role.</param>
public sealed class HasanaServer(string connectionString, Action<IWebHostBuilder>? configure = null) : WebApplicationFactory<Program>
{
    private static readonly DateTimeOffset START = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    public FakeTimeProvider Clock { get; } = new(START);

    public static async Task<HasanaServer> StartAsync(PostgresContainer postgres) => new(await postgres.CreateDatabaseAsync());

    /// <summary>An Application interface called through the HTTP API, exactly as the Blazor client calls it.</summary>
    public T Api<T>() where T : notnull
    {
        ServiceCollection services = new();
        services.AddSingleton(CreateClient());
        services.AddApplicationClient();
        return services.BuildServiceProvider().GetRequiredService<T>();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Hasana", connectionString);
        builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(Clock));
        configure?.Invoke(builder);
    }
}
