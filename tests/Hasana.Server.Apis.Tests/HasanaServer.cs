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
using Hasana.Domain.Inbox;
using Hasana.Domain.Jobs;
using Hasana.Infrastructure.Agents;
using Hasana.Infrastructure.Network;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.GitHub;
using Hasana.Infrastructure.Highlighting;
using Hasana.Infrastructure.Import;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.Jobs;
using Hasana.Infrastructure.Projects;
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
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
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

    /// <summary>The highlighters of every server that does not bring its own, as the grammars each loads take much memory.</summary>
    private static readonly Func<ICodeHighlighter> DEFAULT_HIGHLIGHTER = static () => new CodeHighlighter();
    private static readonly CodeHighlighters SHARED_HIGHLIGHTERS = new(DEFAULT_HIGHLIGHTER);

    private readonly ConcurrentDictionary<CookieContainer, IServiceScope> _clients = new();
    private readonly Lock _startLock = new();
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

    /// <summary>The background workers of a server built with <see cref="WorkersStartedByTests" />.</summary>
    internal IEnumerable<Type> WorkerTypes => Services.GetServices<BackgroundService>().Select(worker => worker.GetType());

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

    /// <summary>An HTTP client that follows redirects and keeps cookies. Tests on several threads may ask for one at once.</summary>
    public new HttpClient CreateClient() => CreateDefaultClient(new RedirectHandler(), new CookieContainerHandler());

    /// <summary>An HTTP client that sends its requests through <paramref name="handlers" />. Tests on several threads may ask for one at once.</summary>
    /// <remarks>The base class would keep each client, and the test it belongs to, until the server stops.</remarks>
    public new HttpClient CreateDefaultClient(params DelegatingHandler[] handlers)
    {
        HttpMessageHandler transport;
        lock (_startLock)
            transport = OnItsWay(Server.CreateHandler());

        foreach (DelegatingHandler handler in handlers.Append(new CookieClockHandler(() => _own.Clock)).Reverse())
        {
            handler.InnerHandler = transport;
            transport = handler;
        }

        return new HttpClient(transport) { BaseAddress = BrowserBaseAddress };
    }

    public override async ValueTask DisposeAsync()
    {
        ClearClientCache();
        await base.DisposeAsync();
    }

    /// <summary>The live updates <paramref name="listener" /> receives from this server, as the Blazor client receives them.</summary>
    internal IChangeFeed ChangeFeed(Listener listener) => FeedOf(listener, Server.CreateHandler());

    /// <summary>The live updates of <paramref name="listener" /> that reach this server through <paramref name="network" />.</summary>
    internal IChangeFeed ChangeFeedThrough(Listener listener, BreakableNetwork network)
    {
        network.InnerHandler = Server.CreateHandler();
        return FeedOf(listener with { Logger = network.Log, Hasana = network.Hasana }, network);
    }

    /// <summary>
    ///     The live updates of <paramref name="listener" /> whose connection negotiates with the hub and
    ///     then fails on every transport, as behind a proxy that lets none through.
    /// </summary>
    internal IChangeFeed ChangeFeedWithoutTransport(Listener listener) => FeedOf(listener, new BlockedTransportHandler(Server.CreateHandler()));

    /// <summary>
    ///     The live updates of <paramref name="listener" /> whose connection starts and then fails on the
    ///     first request it sends to the hub.
    /// </summary>
    internal IChangeFeed ChangeFeedDroppingAfterStart(Listener listener) => FeedOf(listener, new DroppingHandler(Server.CreateHandler()));

    /// <summary>A connection to this server's live updates hub from <paramref name="listener" />, which does not return once closed.</summary>
    internal HubConnection Connect(Listener listener) => HubOf(listener, Server.CreateHandler()).Build();

    /// <summary>A session on the shared server of an install that is not set up yet, or on a server of its own built with <paramref name="configure" />.</summary>
    internal static HasanaSession Start(PostgresContainer postgres, Action<IWebHostBuilder>? configure = null) => postgres.NewInstall(configure);

    /// <summary>A session on the shared server of <paramref name="kind" /> of an install that is not set up yet.</summary>
    internal static HasanaSession Start(PostgresContainer postgres, ServerKind kind) => postgres.NewInstall(kind);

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

    /// <summary>Configuration for a server whose install sends email, which each test finds in its own outbox.</summary>
    internal static void WebWithEmail(IWebHostBuilder builder)
    {
        AllInOne(builder);
        builder.UseSetting(ConfiguredAddress.EMAIL_PUBLIC_URL_KEY, Outbox.PUBLIC_URL);
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(new WorldEmail(() => CallingTest.Current!.World.Outbox)));
    }

    /// <summary>Configuration for a server that serves HTTP, runs every background worker and has each file scanned by the scanner of its test.</summary>
    internal static void AllInOneWithScanner(IWebHostBuilder builder)
    {
        AllInOne(builder);
        builder.UseSetting(FakeClamAv.SETTING, "scanner-of-each-test");
        builder.ConfigureTestServices(services => services.AddSingleton<IMalwareScanner>(new WorldScanner(() => CallingTest.Current!.World.Scanner, TimeProvider.System)));
    }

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

            services.ConfigureDbContext<HasanaDbContext>(options => CompiledQueries.Share(options).AddInterceptors(new Interceptors(), new OwnRows.Noting(null), new OwnRows.Narrowing(), new OwnInstall(null), new RepeatedReads.Answering(null), new Connections(null)));
            ServiceDescriptor settings = services.Last(descriptor => descriptor.ServiceType == typeof(IConfiguration));
            services.AddSingleton<IConfiguration>(provider => new CallingTestConfiguration((IConfiguration)(settings.ImplementationInstance ?? settings.ImplementationFactory!(provider))));
            services.AddHttpContextAccessor();
            services.AddSingleton<IStartupFilter>(new CallingTest.Filter(() => World));
            services.AddSingleton<TimeProvider>(provider => new ScopedTimeProvider(provider.GetRequiredService<IHttpContextAccessor>(), () => World.Clock));
            services.AddSingleton<IAttachmentStorage>(new WorldFiles(() => World.Files));
            services.AddSingleton<INoticeChannel>(new WorldNotices(() => World.Notices));
            services.AddSingleton<ILoggerProvider>(new WorldLog(() => World.Log));
            Type publisher = services.Last(descriptor => descriptor.ServiceType == typeof(IChangePublisher)).ImplementationType!;
            services.AddSingleton<IChangePublisher>(provider => new WorldChanges(() => World.Changes, (IChangePublisher)ActivatorUtilities.CreateInstance(provider, publisher)));
            services.AddScoped<IJobLeases>(provider => new OwnJobLeases(ActivatorUtilities.CreateInstance<JobLeases>(provider)));
            services.AddScoped<INoticeDeliveries>(provider => new OwnNoticeDeliveries(ActivatorUtilities.CreateInstance<NoticeDeliveries>(provider)));
            services.AddSingleton<ISharedProjectLists>(provider => new OwnProjectLists(ActivatorUtilities.CreateInstance<SharedProjectLists>(provider)));
            services.AddScoped<IProjectListReader>(provider => new OwnProjectLists.Reader(ActivatorUtilities.CreateInstance<ProjectListReader>(provider)));
            services.Configure<PasswordHasherOptions>(options => options.IterationCount = 1);
            services.AddHttpClient(ProviderClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Provider));
            services.AddHttpClient(KeepProviderPictureHandler.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.ProviderPictures));
            services.AddHttpClient(GitHubClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.GitHub));
            services.AddHttpClient(AsanaClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Asana));
            services.AddHttpClient(AsanaClient.FILE_HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Asana));
            services.AddHttpClient(PushSender.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Push));
            services.AddHttpClient(TurnstileClient.HTTP_CLIENT_NAME, http => http.Timeout = FakeTurnstile.ANSWER_TIMEOUT).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Turnstile));
            services.AddHttpClient(SlackClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => new CallingTest.ServiceHandler(() => World.Slack));
            services.AddSingleton<IStartConfiguration>(provider => new OwnStartConfiguration(() => World, provider.GetRequiredService<IProviderClient>(), provider.GetRequiredService<TimeProvider>()));
            services.AddSingleton<IRecentChanges>(provider => new OwnRecentChanges(() => World, provider.GetRequiredService<LiveUpdateSettings>(), provider.GetRequiredService<TimeProvider>()));
            if (services.LastOrDefault(descriptor => descriptor.ServiceType == typeof(HubLifetimeManager<>))?.ImplementationType == typeof(DefaultHubLifetimeManager<>))
                services.AddSingleton<HubLifetimeManager<ChangesHub>, OwnGroups>();

            services.AddSingleton(DEFAULT_HIGHLIGHTER);
            services.AddSingleton<ICodeHighlighters>(provider =>
            {
                Func<ICodeHighlighter> factory = provider.GetRequiredService<Func<ICodeHighlighter>>();
                return ReferenceEquals(factory, DEFAULT_HIGHLIGHTER) ? SHARED_HIGHLIGHTERS : new CodeHighlighters(factory);
            });
            services.AddSingleton<ITextWorkshop>(provider => new OwnTextWorkshop(() => World, provider.GetRequiredService<ILogger<TextWorkshop>>()));
            services.AddSingleton<IHostResolver>(Documents);
            services.AddHttpClient(ClientMetadataReader.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Documents);
        });
        configure?.Invoke(builder);
    }

    private ChangeFeed FeedOf(Listener listener, HttpMessageHandler transport) =>
        new(new Uri(BrowserBaseAddress, LiveUpdateMessages.PATH), () => HubOf(listener, transport).Build(), listener.OnSessionEnded, listener.Hasana, listener.Test.World.Clock, listener.Logger);

    private IHubConnectionBuilder HubOf(Listener listener, HttpMessageHandler transport) => new HubConnectionBuilder()
        .WithUrl(new Uri(BrowserBaseAddress, LiveUpdateMessages.PATH), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => new CookieContainerHandler(listener.Cookies)
            {
                InnerHandler = new CookieClockHandler(() => _own.Clock) { InnerHandler = new CallingTest.Handler(listener.Test) { InnerHandler = OnItsWay(transport) } },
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

    /// <summary>Asks the database for a job only once the calling test has queued one the lane takes, as every worker of every test asks each second.</summary>
    private sealed class OwnJobLeases(JobLeases leases) : IJobLeases
    {
        public Task<Job?> ClaimNextAsync(JobLane lane, CancellationToken cancellationToken)
        {
            if (CallingTest.Current is { Rows: { IsReadingAll: false } rows, Interceptors.IsEmpty: true } && !rows.HasJobFor(lane))
                return Task.FromResult<Job?>(null);

            return leases.ClaimNextAsync(lane, cancellationToken);
        }

        public Task RenewAsync(Job claimed) => leases.RenewAsync(claimed);

        public Task CompleteAsync(Job claimed) => leases.CompleteAsync(claimed);

        public Task RecordFailureAsync(Job claimed, Exception exception) => leases.RecordFailureAsync(claimed, exception);

        public Task ReleaseAsync(Job claimed) => leases.ReleaseAsync(claimed);
    }

    /// <summary>Asks the database for due deliveries only once the calling test has one for the channel.</summary>
    private sealed class OwnNoticeDeliveries(NoticeDeliveries deliveries) : INoticeDeliveries
    {
        public Task<IReadOnlyList<long>> ReadDueAsync(NoticeChannel channel, CancellationToken cancellationToken)
        {
            if (CallingTest.Current is { Rows: { IsReadingAll: false } rows, Interceptors.IsEmpty: true } && !rows.HasNoticeDeliveryFor(channel))
                return Task.FromResult<IReadOnlyList<long>>(Array.Empty<long>());

            return deliveries.ReadDueAsync(channel, cancellationToken);
        }

        public Task SendAsync(long deliveryId, CancellationToken cancellationToken) => deliveries.SendAsync(deliveryId, cancellationToken);
    }

    private sealed class UnreachablePublisher : IChangePublisher
    {
        public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) => throw new HttpRequestException("Redis is unreachable.");
    }
}
