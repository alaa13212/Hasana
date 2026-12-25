using System.Net;
using Hasana.Application.Agents;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Forms;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Localisation;
using Hasana.Application.Push;
using Hasana.Application.SignIn;
using Hasana.RemoteService.Server.DependencyInjection;
using Hasana.Server.Apis.Agents;
using Hasana.Server.Apis.AuthenticatorCodes;
using Hasana.Server.Apis.Forms;
using Hasana.Server.Apis.LiveUpdates;
using Hasana.Server.Apis.Localisation;
using Hasana.Server.Apis.Push;
using Hasana.Server.Apis.SignIn;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using StackExchange.Redis.Configuration;

namespace Hasana.Server.Apis.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Where the reading of forwarded headers logs visitors' addresses.</summary>
    private const string FORWARDING_LOG_CATEGORY = "Microsoft.AspNetCore.HttpOverrides";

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
        services.AddOptions<CookiePolicyOptions>().Configure<IConfiguredAddress>(ConfigureCookiePolicy);
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentSession, CookieSession>();
        services.AddScoped<IPageLanguage, AcceptLanguagePage>();
        services.AddScoped<ICurrentBrowser, CookieBrowser>();
        services.AddSingleton(_ => HttpVisitorConnection.LimitReads());
        services.AddScoped<IVisitorConnection, HttpVisitorConnection>();
        services.AddLogging(logging => logging.AddFilter(FORWARDING_LOG_CATEGORY, LogLevel.None));
        services.AddScoped<IPendingProviderSignIn, CookiePendingProviderSignIn>();
        AddHubPublisher(services, settings);
        AddAgentServer(services);
        return services.AddRemoteServiceServer().AddApplicationRefusals();
    }

    /// <summary>Makes every cookie Secure when the address set for the install is https, and otherwise when its request is.</summary>
    private static void ConfigureCookiePolicy(CookiePolicyOptions options, IConfiguredAddress address) =>
        options.Secure = address.IsHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

    private static void AddAgentServer(IServiceCollection services)
    {
        services.AddScoped<IHasanaAddress, HttpHasanaAddress>();
        services.AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true)
            .WithTools<WhoamiTool>()
            .WithTools<AgentReadTools>()
            .WithTools<AgentWriteTools>()
            .WithTools<AgentDecisionTools>()
            .WithTools<AgentPortfolioTools>()
            .WithRequestFilters(filters => filters.AddCallToolFilter(AgentToolGuard.Guard));
    }

    private static void AddHubPublisher(IServiceCollection services, LiveUpdateSettings settings)
    {
        ISignalRServerBuilder signalR = services.AddSignalR();
        if (settings.RedisAddress is { } address)
            signalR.AddStackExchangeRedis(address, options => options.ConnectionFactory = log => ConnectWithSignalRDefaults(options.Configuration, log));

        services.Replace(ServiceDescriptor.Singleton<IChangePublisher, HubChangePublisher>());
    }

    /// <summary>
    ///     Connects to Redis before returning, at the loopback address when <paramref name="configuration" /> names no endpoint, under
    ///     the library name SignalR gives its own connections.
    /// </summary>
    private static Task<IConnectionMultiplexer> ConnectWithSignalRDefaults(ConfigurationOptions configuration, TextWriter log)
    {
        if (configuration.EndPoints.Count == 0)
        {
            configuration.EndPoints.Add(IPAddress.Loopback, 0);
            configuration.SetDefaultPorts();
        }

        configuration.LibraryName = $"{DefaultOptionsProvider.GetProvider(configuration.EndPoints).LibraryName} SignalR";
        return Task.FromResult<IConnectionMultiplexer>(ConnectionMultiplexer.Connect(configuration, log));
    }
}
