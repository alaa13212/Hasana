using Hasana.Application.DependencyInjection;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Shares one client service provider across all test sessions and binds each browser's <see cref="HttpClient" /> per scope.</summary>
internal static class TestApiClientFactory
{
    private static readonly ServiceProvider ROOT = BuildRoot();

    /// <summary>Creates a lightweight scope whose Application service proxies send requests through <paramref name="httpClient" />.</summary>
    public static IServiceScope CreateScope(HttpClient httpClient)
    {
        IServiceScope scope = ROOT.CreateScope();
        scope.ServiceProvider.GetRequiredService<HttpClientSlot>().Client = httpClient;
        return scope;
    }

    private static ServiceProvider BuildRoot()
    {
        ServiceCollection services = new();
        services.AddScoped<HttpClientSlot>();
        services.AddScoped(provider => provider.GetRequiredService<HttpClientSlot>().Client);
        services.AddApplicationClient();
        return services.BuildServiceProvider();
    }

    private sealed class HttpClientSlot
    {
        public HttpClient Client { get; set; } = null!;
    }
}
