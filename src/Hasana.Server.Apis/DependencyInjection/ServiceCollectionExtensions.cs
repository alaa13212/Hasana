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
using Microsoft.AspNetCore.HostFiltering;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using StackExchange.Redis;
using StackExchange.Redis.Configuration;

namespace Hasana.Server.Apis.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>ASP.NET Core's setting of the host names requests may name, separated by semicolons.</summary>
    private const string ALLOWED_HOSTS_KEY = "AllowedHosts";

    /// <summary>The names a browser on the server itself reaches it by.</summary>
    private static readonly string[] LOOPBACK_HOSTS = ["localhost", "127.0.0.1", "[::1]"];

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
        if (string.IsNullOrWhiteSpace(configuration[ALLOWED_HOSTS_KEY]))
            services.AddOptions<HostFilteringOptions>().Configure<IConfiguredAddress>(ConfigureHostFiltering);

        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentSession, CookieSession>();
        services.AddScoped<IPageLanguage, AcceptLanguagePage>();
        services.AddScoped<ICurrentBrowser, CookieBrowser>();
        services.AddSingleton(_ => HttpVisitorConnection.LimitReads());
        services.AddKeyedSingleton(HttpVisitorConnection.UPLOADS, (_, _) => HttpVisitorConnection.LimitUploads());
        services.AddScoped<IVisitorConnection, HttpVisitorConnection>();
        services.AddScoped<IPendingProviderSignIn, CookiePendingProviderSignIn>();
        AddHubPublisher(services, settings);
        AddAgentServer(services);
        return services.AddRemoteServiceServer().AddApplicationRefusals();
    }

    /// <summary>Makes every cookie Secure when the address set for the install is https, and otherwise when its request is.</summary>
    private static void ConfigureCookiePolicy(CookiePolicyOptions options, IConfiguredAddress address) =>
        options.Secure = address.IsHttps ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;

    /// <summary>
    ///     Refuses requests that name a host other than that of an address set for the install or a loopback name, and none when
    ///     no address is set.
    /// </summary>
    private static void ConfigureHostFiltering(HostFilteringOptions options, IConfiguredAddress address)
    {
        if (address.Roots.Count > 0)
            options.AllowedHosts = [.. address.Roots.Select(HostOf), .. LOOPBACK_HOSTS];
    }

    /// <summary>The host of <paramref name="address" /> as a browser names it in the <c>Host</c> header, without the port.</summary>
    private static string HostOf(string address)
    {
        if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri) || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new InvalidOperationException($"Set Hasana__PublicUrl (or Hasana__Email__PublicUrl) to an address that starts with http:// or https://, not '{address}'.");

        return uri.HostNameType == UriHostNameType.IPv6 ? uri.Host : uri.IdnHost;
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
            .WithTools<AgentFormTools>()
            .WithTools<AgentGoalTools>()
            .WithTools<AgentPortfolioTools>()
            .WithTools<AgentProjectTools>()
            .WithTools<AgentRuleTools>()
            .WithTools<AgentTemplateTools>()
            .WithTools<AgentWizardTools>()
            .WithRequestFilters(filters => filters.AddCallToolFilter(AgentToolGuard.Guard));
    }

    private static void AddHubPublisher(IServiceCollection services, LiveUpdateSettings settings)
    {
        ISignalRServerBuilder signalR = services.AddSignalR();
        if (settings.RedisAddress is { } address)
            signalR.AddStackExchangeRedis(address, options => options.ConnectionFactory = log => ConnectWithSignalRDefaults(options.Configuration, log));

        services.AddSingleton(settings);
        services.AddSingleton<IRecentChanges, RecentChanges>();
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
