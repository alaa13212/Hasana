using Hasana.Application.Agents;
using Hasana.Application.DependencyInjection;
using Hasana.Application.LiveUpdates;
using Hasana.Application.SignIn;
using Hasana.RemoteService.Server.DependencyInjection;
using Hasana.Server.Apis.Agents;
using Hasana.Server.Apis.AuthenticatorCodes;
using Hasana.Server.Apis.LiveUpdates;
using Hasana.Server.Apis.SignIn;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;

namespace Hasana.Server.Apis.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers what a server process needs: with <paramref name="shouldServePages" /> the HTTP API, sessions, the hub and the MCP
    ///     server, and without it only a publisher to browsers, when <paramref name="configuration" /> sets a Redis server.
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

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(CookieSession.Configure)
            .AddScheme<AuthenticationSchemeOptions, AgentAuthenticationHandler>(AgentAuthenticationHandler.SCHEME, null);
        services.AddAuthorization(options =>
        {
            options.DefaultPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().RequireAssertion(AuthenticatorCodeGate.AllowsAsync).Build();
            options.AddPolicy(SessionPolicy.NAME, policy => policy.RequireAuthenticatedUser());
            options.AddPolicy(AgentPolicy.NAME, AgentPolicy.Configure);
        });
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentSession, CookieSession>();
        services.AddScoped<IPendingProviderSignIn, CookiePendingProviderSignIn>();
        AddHubPublisher(services, settings);
        AddAgentServer(services);
        return services.AddRemoteServiceServer().AddApplicationRefusals();
    }

    private static void AddAgentServer(IServiceCollection services)
    {
        services.AddScoped<IHasanaAddress, HttpHasanaAddress>();
        services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<WhoamiTool>()
            .WithTools<AgentReadTools>()
            .WithTools<AgentWriteTools>()
            .WithTools<AgentDecisionTools>()
            .WithRequestFilters(filters => filters.AddCallToolFilter(AgentToolGuard.Guard));
    }

    private static void AddHubPublisher(IServiceCollection services, LiveUpdateSettings settings)
    {
        ISignalRServerBuilder signalR = services.AddSignalR();
        if (settings.RedisAddress is { } address)
            signalR.AddStackExchangeRedis(address, options => options.ConnectionFactory = log => ConnectAtOnce(options.Configuration, log));

        services.Replace(ServiceDescriptor.Singleton<IChangePublisher, HubChangePublisher>());
    }

    /// <summary>
    ///     Connects to Redis before returning, so the backplane is connected the moment it is built, and keeps retrying in the
    ///     background while Redis is unreachable.
    /// </summary>
    private static Task<IConnectionMultiplexer> ConnectAtOnce(ConfigurationOptions configuration, TextWriter log)
    {
        configuration.AbortOnConnectFail = false;
        return Task.FromResult<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(configuration, log));
    }
}
