using System.Net;
using Hasana.Application.Attachments;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Email;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Secrets;
using Hasana.Infrastructure.SignIn;
using Hasana.Server.Apis.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

/// <summary>The real Hasana server in-process against a test database, with the clock under the test's control.</summary>
/// <param name="configure">Install configuration and test services for this server, such as its process role.</param>
public sealed class HasanaServer(string connectionString, Action<IWebHostBuilder>? configure = null) : WebApplicationFactory<Program>
{
    /// <summary>The install's key that encrypts organisation secrets.</summary>
    public const string SECRET_KEY = "a test key of at least thirty-two characters";

    /// <summary>The address the tests' browsers reach Hasana at.</summary>
    public const string BROWSER_ADDRESS = "https://hasana.alnoor.example/";

    /// <summary>The time every server's clock starts at.</summary>
    public static readonly DateTimeOffset START = new(2026, 12, 8, 9, 0, 0, TimeSpan.Zero);

    private FakeSignInProvider? _provider;

    public FakeTimeProvider Clock { get; } = new(START);

    /// <summary>The files attached to this server's tasks.</summary>
    public InMemoryAttachmentStorage Files { get; } = new();

    /// <summary>What agents' clients do against this server.</summary>
    internal AgentClientCalls Agents => new(this);

    /// <summary>The sign-in provider every server reaches in place of a real one.</summary>
    public FakeSignInProvider Provider => _provider ??= new FakeSignInProvider(Clock);

    public static async Task<HasanaServer> StartAsync(PostgresContainer postgres) => new(await postgres.CreateDatabaseAsync());

    /// <summary>An Application interface called through the HTTP API, exactly as the Blazor client calls it.</summary>
    public T Api<T>() where T : notnull => Api<T>(CreateClient());

    /// <summary>
    ///     An Application interface called through the HTTP API from a browser holding <paramref name="cookies" />, so
    ///     calls through every interface made with the same cookies share one session, on this server or another.
    /// </summary>
    public T Api<T>(CookieContainer cookies) where T : notnull => Api<T>(CreateDefaultClient(new CookieContainerHandler(cookies)));

    /// <summary>The live updates a browser holding <paramref name="cookies" /> receives from this server, as the Blazor client receives them.</summary>
    public IChangeFeed ChangeFeed(CookieContainer cookies) => new ChangeFeed(new Uri(Server.BaseAddress, LiveUpdateMessages.PATH), () => Connect(cookies), NullLogger<ChangeFeed>.Instance);

    /// <summary>A connection to this server's live updates hub from a browser holding <paramref name="cookies" />.</summary>
    public HubConnection Connect(CookieContainer cookies) => new HubConnectionBuilder()
        .WithUrl(new Uri(Server.BaseAddress, LiveUpdateMessages.PATH), options =>
        {
            options.Transports = HttpTransportType.LongPolling;
            options.HttpMessageHandlerFactory = _ => new CookieContainerHandler(cookies) { InnerHandler = Server.CreateHandler() };
        })
        .Build();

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

    /// <summary>
    ///     Runs <c>admin-link</c> with <paramref name="answers" /> against this server's database as the image would,
    ///     printing to <paramref name="output" />.
    /// </summary>
    internal Task<int> RunAdminLinkAsync(TextWriter output, params string[] answers)
    {
        string[] args = [.. answers, $"--ConnectionStrings:Hasana={connectionString}"];
        return AdminLinkCommand.RunAsync(args, new CommandContext(output, Clock));
    }

    /// <summary>Configuration for a server in <paramref name="role" /> that runs <see cref="Greeting" /> jobs into <paramref name="inbox" />.</summary>
    internal static Action<IWebHostBuilder> Greeting(ProcessRole role, GreetingInbox inbox) => builder =>
    {
        builder.UseSetting(InstallConfiguration.ROLE_KEY, role.ToString());
        builder.ConfigureTestServices(services => services.AddSingleton(inbox).AddJob<Greeting, GreetingHandler>());
    };

    /// <summary>Configuration for a server whose install shares live updates between web containers through the Redis at <paramref name="address" />.</summary>
    internal static Action<IWebHostBuilder> Redis(string address) => builder => builder.UseSetting(LiveUpdateSettings.REDIS_KEY, address);

    /// <summary>Configuration for a worker whose install shares live updates through the Redis at <paramref name="address" />.</summary>
    internal static Action<IWebHostBuilder> WorkerOnRedis(string address) => builder =>
    {
        builder.UseSetting(InstallConfiguration.ROLE_KEY, nameof(ProcessRole.Worker));
        Redis(address)(builder);
    };

    /// <summary>Configuration for a server whose live updates cannot be published, as when the Redis server is unreachable.</summary>
    internal static void FailingPublisher(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IChangePublisher, UnreachablePublisher>());

    /// <summary>Configuration for a server whose live updates never finish publishing, as when the Redis server accepts the connection and then says nothing.</summary>
    internal static void HangingPublisher(IWebHostBuilder builder) =>
        builder.ConfigureTestServices(services => services.AddSingleton<IChangePublisher, SilentPublisher>());

    /// <summary>Configuration for a server whose install sends email, into <paramref name="outbox" />.</summary>
    internal static Action<IWebHostBuilder> Email(Outbox outbox) => builder =>
    {
        builder.UseSetting("Hasana:Email:PublicUrl", Outbox.PUBLIC_URL);
        builder.ConfigureTestServices(services => services.AddSingleton<IEmailSender>(outbox));
    };

    /// <summary>Configuration for a server whose notices also go through <paramref name="channel" />.</summary>
    internal static Action<IWebHostBuilder> Notices(RecordingNoticeChannel channel) => builder =>
        builder.ConfigureTestServices(services => services.AddSingleton<INoticeChannel>(channel));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("ConnectionStrings:Hasana", connectionString);
        builder.UseSetting(OrganisationSecrets.KEY_SETTING, SECRET_KEY);
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IAttachmentStorage>(Files);
            services.AddHttpClient(ProviderClient.HTTP_CLIENT_NAME).ConfigurePrimaryHttpMessageHandler(() => Provider);
        });
        configure?.Invoke(builder);
    }

    private static T Api<T>(HttpClient client) where T : notnull
    {
        ServiceCollection services = new();
        services.AddSingleton(client);
        services.AddApplicationClient();
        return services.BuildServiceProvider().GetRequiredService<T>();
    }

    private sealed class SilentPublisher : IChangePublisher
    {
        public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) => new TaskCompletionSource().Task.WaitAsync(cancellationToken);
    }

    private sealed class UnreachablePublisher : IChangePublisher
    {
        public Task PublishAsync(IReadOnlyList<LiveItem> items, CancellationToken cancellationToken) => throw new HttpRequestException("Redis is unreachable.");
    }
}
