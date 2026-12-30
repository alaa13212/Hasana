using Hasana.Application.DependencyInjection;
using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Tests;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Mvc.Testing.Handlers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Apis.Tests;

public sealed class LiveUpdateChurnTests(PostgresContainer postgres)
{
    private const int STEPS = 100;
    private const int PLACES = 6;
    private const int SETTLING_STEPS = 60;

    private static readonly TimeSpan STEP = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan PAUSE = TimeSpan.FromMilliseconds(20);
    private static readonly TimeSpan QUIET = TimeSpan.FromMilliseconds(200);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task The_hub_ends_up_with_exactly_what_is_still_watched_after_components_came_and_went(int seed)
    {
        HubTrouble hub = new();
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres, hub.Configure);
        ArtCast cast = await ArtCast.StartAsync(workspace);
        long project = await cast.Mona.CreateProjectAsync("Spring release", cast.ArtId);
        List<LiveItem> items = [new(LiveItemKind.Project, project), new(LiveItemKind.ProjectFields, project), LiveItem.ProjectList, new(LiveItemKind.Drafts, cast.Mona.Id)];
        for (int number = 0; number < 8; number++)
            items.Add(new LiveItem(LiveItemKind.Task, await cast.Mona.QuickAddAsync(project, $"Frame {number}")));

        BreakableNetwork network = new();
        await using ServiceProvider services = new ServiceCollection()
            .AddLogging()
            .AddSingleton(workspace.Server.CreateDefaultClient(new CookieContainerHandler(cast.Mona.Browser)))
            .AddApplicationClient()
            .AddServerClient()
            .AddSingleton<NavigationManager, FixedPlace>()
            .AddSingleton<IBrowserDocument, StubBrowserDocument>()
            .AddSingleton<IBrowserCopies, StubBrowserCopies>()
            .AddSingleton<IBrowserOffline, StubBrowserOffline>()
            .AddSingleton<IBrowserStorage, StubBrowserStorage>()
            .AddSingleton(workspace.Server.ChangeFeedThrough(cast.Mona.Browser, network))
            .AddSingleton<IConnection>(new Connection(workspace.Server.Clock))
            .AddSingleton<TimeProvider>(workspace.Server.Clock)
            .BuildServiceProvider();
        await using HtmlRenderer renderer = new(services, NullLoggerFactory.Instance);
        Screen screen = new();
        await renderer.Dispatcher.InvokeAsync(() => renderer.BeginRenderingComponent<Host>(ParameterView.FromDictionary(new Dictionary<string, object?> { [nameof(Host.Screen)] = screen })));
        Churn churn = new(hub, network, workspace.Server.Clock, renderer.Dispatcher, screen, items.ToArray(), new Random(seed));

        await churn.RunAsync(isBreaking: true);
        network.IsBroken = false;
        LiveItem unseen = new(LiveItemKind.Task, await cast.Mona.QuickAddAsync(project, "Last frame"));
        await renderer.Dispatcher.InvokeAsync(() => screen.Show(PLACES, [unseen]));
        await churn.AssertSettledAsync();

        int opened = hub.Opened;
        await churn.RunAsync(isBreaking: false);
        await churn.AssertSettledAsync();
        Assert.Equal(opened, hub.Opened);
    }

    /// <summary>One browser whose components come and go at random while its hub fails, answers slowly and is out of reach at times.</summary>
    private sealed record Churn(HubTrouble Hub, BreakableNetwork Network, FakeTimeProvider Clock, Dispatcher Browser, Screen Screen, LiveItem[] Items, Random Random)
    {
        public async Task RunAsync(bool isBreaking)
        {
            Hub.OnList = asked => asked % 2 == 1 ? throw new InvalidOperationException("The database is away.") : Task.Delay(TimeSpan.FromMilliseconds(asked % 4 * 5), TimeProvider.System, Ct);
            for (int step = 0; step < STEPS; step++)
            {
                int place = Random.Next(PLACES);
                LiveItem[]? shown = Random.Next(3) == 0 ? null : Random.GetItems(Items, Random.Next(1, 7)).Distinct().ToArray();
                await Browser.InvokeAsync(() => Screen.Show(place, shown));
                if (Random.Next(4) == 0)
                    await Task.Delay(TimeSpan.FromMilliseconds(Random.Next(15)), TimeProvider.System, Ct);

                if (isBreaking && Random.Next(12) == 0)
                    Network.IsBroken = !Network.IsBroken;

                if (isBreaking && Random.Next(20) == 0)
                    Clock.Advance(TimeSpan.FromMinutes(30));
                else if (Random.Next(5) == 0)
                    Clock.Advance(STEP);
            }

            Hub.OnList = _ => Task.CompletedTask;
        }

        /// <summary>
        ///     Fails unless the hub soon has the browser's one connection in the groups of exactly what the components on the screen watch,
        ///     and keeps it so. The hub has a connection that broke until it notices, so only an item never watched before shows that the browser returned.
        /// </summary>
        public async Task AssertSettledAsync()
        {
            List<string> watched = await Browser.InvokeAsync(() => Screen.Places.Values.SelectMany(place => place.Items).Distinct().Select(item => item.ToGroupName()).Order().ToList());
            Assert.NotEmpty(watched);
            for (int attempt = 0; attempt < SETTLING_STEPS && !Hub.Joined.SequenceEqual(watched); attempt++)
            {
                Clock.Advance(STEP);
                await Task.Delay(PAUSE, TimeProvider.System, Ct);
            }

            await Task.Delay(QUIET, TimeProvider.System, Ct);
            Assert.Equal(watched, Hub.Joined);
        }
    }

    /// <summary>A browser that stays on one page.</summary>
    private sealed class FixedPlace : NavigationManager
    {
        public FixedPlace() => Initialize("https://hasana.test/", "https://hasana.test/");
    }

    private sealed class Host : ComponentBase
    {
        [Parameter, EditorRequired]
        public Screen Screen { get; set; } = null!;

        protected override void OnInitialized() => Screen.Changed = StateHasChanged;

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            foreach ((int key, LiveItem[] items) in Screen.Places.OrderBy(place => place.Key).Select(place => place.Value))
            {
                builder.OpenComponent<Watcher>(0);
                builder.SetKey(key);
                builder.AddComponentParameter(1, nameof(Watcher.Items), items);
                builder.CloseComponent();
            }
        }
    }

    /// <summary>What the browser shows: at each place a component, a new one each time, that watches some items.</summary>
    private sealed class Screen
    {
        private int _shown;

        public Dictionary<int, (int Key, LiveItem[] Items)> Places { get; } = new();

        public Action Changed { get; set; } = () => { };

        /// <summary>Shows a component for <paramref name="items" /> at <paramref name="place" />, now and then the one already there; none when null.</summary>
        public void Show(int place, LiveItem[]? items)
        {
            if (items is null)
                Places.Remove(place);
            else
                Places[place] = (_shown++ % 3 == 0 && Places.TryGetValue(place, out (int Key, LiveItem[] Items) there) ? there.Key : _shown + PLACES, items);

            Changed();
        }
    }

    private sealed class Watcher : ActingComponentBase
    {
        private bool _isRead;

        [Parameter, EditorRequired]
        public LiveItem[] Items { get; set; } = [];

        /// <summary>The first item is known before the read and the others after it, as for a page and its rows.</summary>
        protected override IEnumerable<LiveItem> Watching => _isRead ? Items : Items.Take(1);

        protected override Task OnInitializedAsync() => LoadAsync();

        protected override async Task ReadAsync(CancellationToken cancellationToken)
        {
            await Task.Yield();
            _isRead = true;
        }
    }
}
