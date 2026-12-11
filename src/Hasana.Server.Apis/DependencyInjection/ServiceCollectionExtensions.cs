using Hasana.Application.DependencyInjection;
using Hasana.Application.LiveUpdates;
using Hasana.Application.SignIn;
using Hasana.RemoteService.Server.DependencyInjection;
using Hasana.Server.Apis.AuthenticatorCodes;
using Hasana.Server.Apis.LiveUpdates;
using Hasana.Server.Apis.SignIn;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.Server.Apis.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers what a server process needs. With <paramref name="shouldServePages" /> that is the versioned HTTP API, the cookie sessions that sign
    ///     people in to it and the live updates hub; map them with <c>MapRemoteServices()</c> and <c>MapLiveUpdates()</c>. Without it, only a publisher
    ///     that reaches the browsers on every web container, and only when <paramref name="configuration" /> sets a Redis server. Several web containers share live updates through that server.
    /// </summary>
    public static IServiceCollection AddServerApis(this IServiceCollection services, IConfiguration configuration, bool shouldServePages)
    {
        LiveUpdateSettings settings = LiveUpdateSettings.Read(configuration);
        if (!shouldServePages)
        {
            if (settings.RedisAddress is not null)
                AddHubPublisher(services, settings);

            return services;
        }

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(CookieSession.Configure);
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(AuthenticatorCodeGate.AllowsAsync).Build();
            options.AddPolicy(SessionPolicy.NAME, policy => policy.RequireAuthenticatedUser());
        });
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentSession, CookieSession>();
        services.AddScoped<IPendingProviderSignIn, CookiePendingProviderSignIn>();
        AddHubPublisher(services, settings);
        return services.AddRemoteServiceServer().AddApplicationRefusals();
    }

    private static void AddHubPublisher(IServiceCollection services, LiveUpdateSettings settings)
    {
        ISignalRServerBuilder signalR = services.AddSignalR();
        if (settings.RedisAddress is { } address)
            signalR.AddStackExchangeRedis(address);

        services.Replace(ServiceDescriptor.Singleton<IChangePublisher, HubChangePublisher>());
    }
}
