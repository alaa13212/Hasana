using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Security.Claims;
using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Email;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.Push;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.SignIn;
using Hasana.Infrastructure.Slack;
using Hasana.Infrastructure.Turnstile;
using Hasana.Server.Apis.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>The real Hasana server in-process against a test database, with the clock under the test's control.</summary>
/// <param name="configure">Install configuration and test services for this server, such as its process role.</param>
/// <param name="shouldPrepareDatabase">Whether the startup migration hosted service runs when this server starts.</param>
public sealed class HasanaServer(string connectionString, Action<IWebHostBuilder>? configure = null, bool shouldPrepareDatabase = false) : WebApplicationFactory<Program>
{
    /// <summary>The install's key that encrypts organisation secrets.</summary>
    public const string SECRET_KEY = "a test key of at least thirty-two characters";

    /// <summary>The address a browser names as Hasana's own when it starts a sign-in.</summary>
    public const string BROWSER_ADDRESS = "https://hasana.alnoor.example/";

    /// <summary>The time every server's clock starts at.</summary>
    public static readonly DateTimeOffset START = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    /// <summary>The compiled queries of every server, without the limit EF Core sets by default.</summary>
    private static readonly MemoryCache COMPILED_QUERIES = new(new MemoryCacheOptions());

    private readonly ConcurrentDictionary<CookieContainer, IServiceScope> _clients = new();
    private readonly Lock _clientsLock = new();
    private readonly OutsideWorld _own = new(new FakeTimeProvider(START));

    /// <summary>Whether browsers reach this server through a proxy that ends TLS, as an install with an https address is reached.</summary>
    private bool IsBehindTlsProxy => Services.GetRequiredService<IConfiguredAddress>().IsHttps;

    private Uri BrowserBaseAddress => IsBehindTlsProxy ? TlsProxyHandler.ADDRESS : Server.BaseAddress;

    /// <summary>The database connection string this server runs against.</summary>
    public string ConnectionString => connectionString;

    public FakeTimeProvider Clock => _own.Clock;

    /// <summary>The files attached to this server's tasks.</summary>
    public InMemoryAttachmentStorage Files => _own.Files;

    /// <summary>The sign-in provider every server reaches in place of a real one.</summary>
    public FakeSignInProvider Provider => _own.Provider;

    internal FakeGitHub GitHub => _own.GitHub;

    /// <summary>The address that requests naming no test come from.</summary>
    public IPAddress VisitorAddress
    {
        get => _own.VisitorAddress;
        set => _own.VisitorAddress = value;
    }

    /// <summary>Per-host metadata document handlers registered on this server.</summary>
    internal RoutedAgentClientDocuments Documents { get; } = new();

    /// <summary>What the calls of a test that has this server for itself meet outside it.</summary>
    internal OutsideWorld Own => _own;

    /// <summary>What the code running now meets outside the server: the calling test's, or else this server's own.</summary>
    private OutsideWorld World => CallingTest.Current?.World ?? _own;

    /// <summary>An Application interface called through the HTTP API, exactly as the Blazor client calls it.</summary>
    public T Api<T>() where T : notnull => Api<T>(new CookieContainer());

    /// <summary>
    ///     An Application interface called through the HTTP API from a browser holding <paramref name="cookies" />, so
    ///     calls through every interface made with the same cookies share one session, on this server or another.
    /// </summary>
    public T Api<T>(CookieContainer cookies) where T : notnull =>
        _clients.GetOrAdd(cookies, BuildClientScope).ServiceProvider.GetRequiredService<T>();

    /// <summary>Creates a browser holding a sealed session cookie for <paramref name="personId" /> stamped at <paramref name="issuedAt" />.</summary>
    public CookieContainer CreateSessionBrowser(long personId, DateTimeOffset issuedAt)
    {
        CookieAuthenticationOptions options = Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>()
            .Get(CookieAuthenticationDefaults.AuthenticationScheme);
        Claim id = new(ClaimTypes.NameIdentifier, personId.ToInvariantString());
        ClaimsPrincipal principal = new(new ClaimsIdentity([id], CookieAuthenticationDefaults.AuthenticationScheme));
        AuthenticationProperties properties = new()
        {
            IsPersistent = true,
            IssuedUtc = issuedAt,
            ExpiresUtc = issuedAt + options.ExpireTimeSpan,
        };
        properties.Items["hasana.rechecked-at"] = issuedAt.ToString("O", CultureInfo.InvariantCulture);
        AuthenticationTicket ticket = new(principal, properties, CookieAuthenticationDefaults.AuthenticationScheme);
        string sealedCookie = options.TicketDataFormat.Protect(ticket);
        CookieContainer browser = new();
        browser.Add(Server.BaseAddress, new Cookie(options.Cookie.Name!, sealedCookie, "/"));
        return browser;
    }

    /// <summary>The live updates a browser holding <paramref name="cookies" /> receives from this server, as the Blazor client receives them.</summary>
    internal IChangeFeed ChangeFeed(CookieContainer cookies, Action? onSessionEnded = null, CallingTest? test = null) => FeedOf(new Listener(cookies, Server.CreateHandler()) { Test = test, OnSessionEnded = onSessionEnded ?? (() => { }) });

    /// <summary>The live updates of a browser holding <paramref name="cookies" /> that reach this server through <paramref name="network" />.</summary>
    internal IChangeFeed ChangeFeedThrough(CookieContainer cookies, BreakableNetwork network, CallingTest? test)
    {
        network.InnerHandler = Server.CreateHandler();
        return FeedOf(new Listener(cookies, network) { Test = test, Logger = network.Log });
    }

    /// <summary>
    ///     The live updates of a browser holding <paramref name="cookies" /> whose connection negotiates with the hub and
    ///     then fails on every transport, as behind a proxy that lets none through.
    /// </summary>
    internal IChangeFeed ChangeFeedWithoutTransport(CookieContainer cookies, CallingTest? test) => FeedOf(new Listener(cookies, new BlockedTransportHandler(Server.CreateHandler())) { Test = test });

    /// <summary>
    ///     The live updates of a browser holding <paramref name="cookies" /> whose connection starts and then fails on the
    ///     first request it sends to the hub.
    /// </summary>
    internal IChangeFeed ChangeFeedDroppingAfterStart(CookieContainer cookies, CallingTest? test) => FeedOf(new Listener(cookies, new DroppingHandler(Server.CreateHandler())) { Test = test });

    /// <summary>A connection to this server's live updates hub from a browser holding <paramref name="cookies" />, which does not return once closed.</summary>
    internal HubConnection Connect(CookieContainer cookies, CallingTest? test = null) => HubOf(new Listener(cookies, Server.CreateHandler()) { Test = test }).Build();

    /// <summary>Starts a provider sign-in through <paramref name="signIn" />: the address the browser goes to the provider at.</summary>
    public static Task<string> StartProviderSignInAsync(ISignInService signIn) =>
        signIn.StartProviderSignInAsync(new ProviderSignInStart { HasanaAddress = BROWSER_ADDRESS }, TestContext.Current.CancellationToken);

    /// <summary>
    ///     Signs <paramref name="account" /> in through the fake provider in the browser holding <paramref name="cookies" />;
    ///     the person the browser's session then belongs to.
    /// </summary>
    public async Task<SignedInPerson?> SignInThroughProviderAsync(CookieContainer cookies, ProviderAccount account)
    {
        ISignInService signIn = Api<ISignInService>(cookies);
        ProviderSignInFinish answer = Provider.SignIn(await StartProviderSignInAsync(signIn), account);
        await signIn.FinishProviderSignInAsync(answer, TestContext.Current.CancellationToken);
        return (await signIn.GetStateAsync(TestContext.Current.CancellationToken)).Person;
    }

    /// <summary>Has the server forget what it read from the database at its start.</summary>
    public void Forget() => Services.GetRequiredService<IStartConfiguration>().Forget();

    /// <summary>The background workers of a server built with <see cref="WorkersStartedByTests" />.</summary>
    internal IEnumerable<Type> WorkerTypes => Services.GetServices<BackgroundService>().Select(worker => worker.GetType());

    /// <summary>Starts the background workers of a server built with <see cref="WorkersStartedByTests" />, as a fresh server starts them.</summary>
    public async Task StartWorkersAsync()
    {
        foreach (BackgroundService worker in Services.GetServices<BackgroundService>())
            await worker.StartAsync(CancellationToken.None);
    }

    /// <summary>Stops the background workers of a server built with <see cref="WorkersStartedByTests" />, cancelling whatever they run.</summary>
    public async Task StopWorkersAsync()
    {
        foreach (BackgroundService worker in Services.GetServices<BackgroundService>())
            await worker.StopAsync(CancellationToken.None);
    }

    /// <summary>An HTTP client that follows redirects and keeps cookies. Tests on several threads may ask for one at once.</summary>
    public new HttpClient CreateClient() => CreateDefaultClient(new RedirectHandler(), new CookieContainerHandler());

    /// <summary>An HTTP client that sends its requests through <paramref name="handlers" />. Tests on several threads may ask for one at once.</summary>
    /// <remarks>The base class adds each client to a plain list and disposes them all at the end; adding at once can leave an empty entry there.</remarks>
    public new HttpClient CreateDefaultClient(params DelegatingHandler[] handlers)
    {
        lock (_clientsLock)
        {
            CookieClockHandler cookieClock = new(() => _own.Clock);
            HttpClient client = base.CreateDefaultClient(IsBehindTlsProxy ? [.. handlers, cookieClock, new TlsProxyHandler()] : [.. handlers, cookieClock]);
            client.BaseAddress = BrowserBaseAddress;
            return client;
        }
    }

    public override async ValueTask DisposeAsync()
    {
        ClearClientCache();
        await base.DisposeAsync();
    }

    /// <summary>A session on the shared server of an install that is not set up yet.</summary>
    internal static async Task<HasanaSession> StartAsync(PostgresContainer postgres)
    {
        await postgres.EmptyAsync();
        return postgres.Session();
    }

    /// <summary>
    ///     Runs <c>admin-link</c> with <paramref name="answers" /> against this server's database as the image would,
    ///     using <paramref name="context" />.
    /// </summary>
    internal Task<int> RunAdminLinkAsync(CommandContext context, params string[] answers)
    {
        string[] args = [.. answers, $"--ConnectionStrings:Hasana={connectionString}"];
        return AdminLinkCommand.RunAsync(args, context);
    }

    /// <summary>Runs <c>admin-link</c> using this server's clock.</summary>
    internal Task<int> RunAdminLinkAsync(TextWriter output, params string[] answers) =>
        RunAdminLinkAsync(new CommandContext(output, Clock), answers);

    /// <summary>Configuration for a server in <paramref name="role" /> that runs <see cref="Greeting" /> jobs into <paramref name="inbox" />.</summary>
    internal static Action<IWebHostBuilder> Greeting(ProcessRole role, GreetingInbox inbox) => builder =>
    {
        builder.UseSetting(InstallConfiguration.ROLE_KEY, role.ToString());
        builder.ConfigureTestServices(services => services.AddSingleton(inbox).AddJob<Greeting, GreetingHandler>());
    };

    /// <summary>Configuration for a server that serves HTTP and runs every background worker.</summary>
    internal static void AllInOne(IWebHostBuilder builder) =>
        builder.UseSetting(InstallConfiguration.ROLE_KEY, nameof(ProcessRole.All));

    /// <summary>Configuration for a server that serves HTTP without running the background job worker.</summary>
    internal static void WebOnly(IWebHostBuilder builder) =>
        builder.UseSetting(InstallConfiguration.ROLE_KEY, nameof(ProcessRole.Web));

    /// <summary>Configuration for a server like that of <see cref="WebOnly" /> whose install has an https address.</summary>
    internal static void WebOnHttps(IWebHostBuilder builder)
    {
        WebOnly(builder);
        builder.UseSetting(ConfiguredAddress.PUBLIC_URL_KEY, "https://hasana.example");
    }

    /// <summary>
    ///     Configuration for a server whose background workers the host leaves alone, so tests start and stop them around
    ///     each reuse of the server.
    /// </summary>
    internal static void WorkersStartedByTests(IWebHostBuilder builder) => builder.ConfigureTestServices(services =>
    {
        List<ServiceDescriptor> workers = services
            .Where(descriptor => descriptor.ServiceType == typeof(IHostedService)
                                 && descriptor.ImplementationType?.IsSubclassOf(typeof(BackgroundService)) == true
                                 && descriptor.ImplementationType.Assembly == typeof(Infrastructure.AssemblyMarker).Assembly)
            .ToList();
        foreach (ServiceDescriptor worker in workers)
        {
            services.Remove(worker);
            services.AddSingleton(typeof(BackgroundService), worker.ImplementationType!);
        }
    });

    /// <summary>Configuration for a server whose install shares live updates between web containers through the Redis at <paramref name="address" />.</summary>
    internal static Action<IWebHostBuilder> Redis(string address) => builder =>
    {
        WebOnly(builder);
        builder.UseSetting(LiveUpdateSettings.REDIS_KEY, address);
    };

    /// <summary>Configuration for a worker whose install shares live updates through the Redis at <paramref name="address" />.</summary>
    internal static Action<IWebHostBuilder> WorkerOnRedis(string address) => builder =>
    {
        builder.UseSetting(InstallConfiguration.ROLE_KEY, nameof(ProcessRole.Worker));
        builder.UseSetting(LiveUpdateSettings.REDIS_KEY, address);
    };

    /// <summary>Configuration for a server whose live updates cannot be published, as when the Redis server is unreachable.</summary>
    internal static void FailingPublisher(IWebHostBuilder builder)
    {
        WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IChangePublisher, UnreachablePublisher>());
    }

    /// <summary>Configuration for a server whose live updates stay unanswered in <paramref name="publisher" />, as when the Redis server accepts the connection and then says nothing.</summary>
    internal static Action<IWebHostBuilder> HeldPublisher(HeldChangePublisher publisher) => builder =>
    {
        WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IChangePublisher>(publisher));
    };

    /// <summary>Configuration for a server whose install sends email, into <paramref name="outbox" />.</summary>
    internal static Action<IWebHostBuilder> Email(Outbox outbox) => builder =>
    {
        WebOnly(builder);
        builder.UseSetting(ConfiguredAddress.EMAIL_PUBLIC_URL_KEY, Outbox.PUBLIC_URL);
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(outbox));
    };

    /// <summary>As <see cref="Email(Outbox)" />, for a server that also logs into <paramref name="log" />.</summary>
    internal static Action<IWebHostBuilder> Email(Outbox outbox, ServerLog log) => builder =>
    {
        Email(outbox)(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(log));
    };

    /// <summary>Configuration for a server whose notices also go through <paramref name="channel" />.</summary>
    internal static Action<IWebHostBuilder> Notices(RecordingNoticeChannel channel) => builder =>
    {
        WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<INoticeChannel>(channel));
    };

    /// <summary>Configuration for a server whose live updates go through <paramref name="publisher" />.</summary>
    internal static Action<IWebHostBuilder> Changes(RecordingChangePublisher publisher) => builder =>
    {
        WebOnly(builder);
        builder.ConfigureTestServices(services => services.AddSingleton<IChangePublisher>(publisher));
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureLogging(logging => logging.ClearProviders());
        builder.UseSetting("ConnectionStrings:Hasana", connectionString);
        builder.UseSetting(OrganisationSecrets.KEY_SETTING, SECRET_KEY);
        builder.ConfigureTestServices(services =>
        {
            if (!shouldPrepareDatabase)
            {
                ServiceDescriptor? prepare = services.FirstOrDefault(descriptor => descriptor.ImplementationType == typeof(PrepareDatabaseOnStart));
                if (prepare is not null)
                    services.Remove(prepare);
            }

            services.ConfigureDbContext<HasanaDbContext>(options => options.UseMemoryCache(COMPILED_QUERIES).AddInterceptors(new Interceptors(), new OwnRows.Noting(null), new OwnRows.Narrowing(), new OwnNames(null), new Connections(null)));
            ServiceDescriptor settings = services.Last(descriptor => descriptor.ServiceType == typeof(IConfiguration));
            services.AddSingleton<IConfiguration>(provider => new CallingTestConfiguration((IConfiguration)(settings.ImplementationInstance ?? settings.ImplementationFactory!(provider))));
            services.AddHttpContextAccessor();
            services.AddSingleton<IStartupFilter>(new CallingTest.Filter(() => World));
            services.AddSingleton<TimeProvider>(provider => new ScopedTimeProvider(provider.GetRequiredService<IHttpContextAccessor>(), () => World.Clock));
            services.AddSingleton<IAttachmentStorage>(new WorldFiles(() => World.Files));
            services.Configure<PasswordHasherOptions>(options => options.IterationCount = 1);
            services.AddHttpClient(ProviderClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Provider));
            services.AddHttpClient(GitHubClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.GitHub));
            services.AddHttpClient(AsanaClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Asana));
            services.AddHttpClient(PushSender.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Push));
            services.AddHttpClient(TurnstileClient.HTTP_CLIENT_NAME, http => http.Timeout = FakeTurnstile.ANSWER_TIMEOUT).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Turnstile));
            services.AddHttpClient(SlackClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Slack));
            services.AddSingleton<IHostResolver>(Documents);
            services.AddHttpClient(ClientMetadataReader.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Documents);
        });
        configure?.Invoke(builder);
    }

    private ChangeFeed FeedOf(Listener listener) =>
        new(new Uri(BrowserBaseAddress, LiveUpdateMessages.PATH), () => HubOf(listener).Build(), listener.OnSessionEnded, listener.Test?.World.Clock ?? _own.Clock, listener.Logger);

    private IHubConnectionBuilder HubOf(Listener listener) => new HubConnectionBuilder()
        .WithUrl(new Uri(BrowserBaseAddress, LiveUpdateMessages.PATH), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => new CookieContainerHandler(listener.Cookies)
            {
                InnerHandler = new CookieClockHandler(() => _own.Clock) { InnerHandler = listener.Test is null ? OnItsWay(listener.Transport) : new CallingTest.Handler(listener.Test) { InnerHandler = OnItsWay(listener.Transport) } },
            };
        });

    /// <summary><paramref name="transport" />, through the proxy that ends TLS if the server is behind one.</summary>
    private HttpMessageHandler OnItsWay(HttpMessageHandler transport) => IsBehindTlsProxy ? new TlsProxyHandler { InnerHandler = transport } : transport;

    private IServiceScope BuildClientScope(CookieContainer cookies) =>
        TestApiClientFactory.CreateScope(CreateDefaultClient(new FailureDetailHandler(), new CookieContainerHandler(cookies)));

    private void ClearClientCache()
    {
        foreach (IServiceScope scope in _clients.Values)
            scope.Dispose();

        _clients.Clear();
    }

    private sealed class BlockedTransportHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.Method == HttpMethod.Get ? throw new HttpRequestException("The proxy refused the transport.") : base.SendAsync(request, cancellationToken);
    }

    private sealed class DroppingHandler(HttpMessageHandler inner) : DelegatingHandler(inner)
    {
        private const int REQUESTS_TO_START = 2;

        private int _posts;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.Method == HttpMethod.Post && Interlocked.Increment(ref _posts) > REQUESTS_TO_START
                ? throw new HttpRequestException("The connection dropped.")
                : base.SendAsync(request, cancellationToken);
    }

    /// <summary>A browser holding <paramref name="Cookies" /> that listens for live updates over <paramref name="Transport" />.</summary>
    private sealed record Listener(CookieContainer Cookies, HttpMessageHandler Transport)
    {
        public CallingTest? Test { get; init; }

        public Action OnSessionEnded { get; init; } = () => { };

        public ILogger<ChangeFeed> Logger { get; init; } = NullLogger<ChangeFeed>.Instance;
    }

    private sealed class UnreachablePublisher : IChangePublisher
    {
        public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) => throw new HttpRequestException("Redis is unreachable.");
    }
}
