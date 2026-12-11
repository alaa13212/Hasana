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
    ///     Registers the versioned HTTP API, the cookie sessions that sign people in to it and the live updates hub, which several web
    ///     containers share through the Redis server in <paramref name="configuration" />, if any. Map them with <c>MapRemoteServices()</c> and <c>MapLiveUpdates()</c>.
    /// </summary>
    public static IServiceCollection AddServerApis(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(CookieSession.Configure);
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(AuthenticatorCodeGate.AllowsAsync).Build();
            options.AddPolicy(SessionPolicy.NAME, policy => policy.RequireAuthenticatedUser());
        });
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentSession, CookieSession>();
        services.AddScoped<IPendingProviderSignIn, CookiePendingProviderSignIn>();
        AddHubPublisher(services, LiveUpdateSettings.Read(configuration));
        return services.AddRemoteServiceServer().AddApplicationRefusals();
    }

    /// <summary>
    ///     Replaces the publisher that publishes nothing with one that reaches the browsers on every web container through the Redis
    ///     server in <paramref name="configuration" />, for a process that serves no browsers itself; keeps it when no Redis server is set.
    /// </summary>
    public static IServiceCollection AddLiveUpdatePublisher(this IServiceCollection services, IConfiguration configuration)
    {
        LiveUpdateSettings settings = LiveUpdateSettings.Read(configuration);
        if (settings.RedisAddress is not null)
            AddHubPublisher(services, settings);

        return services;
    }

    private static void AddHubPublisher(IServiceCollection services, LiveUpdateSettings settings)
    {
        ISignalRServerBuilder signalR = services.AddSignalR();
        if (settings.RedisAddress is { } address)
            signalR.AddStackExchangeRedis(address);

        services.Replace(ServiceDescriptor.Singleton<IChangePublisher, HubChangePublisher>());
    }
}
