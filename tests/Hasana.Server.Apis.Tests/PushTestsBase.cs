using System.Text.Json.Nodes;
using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.Push;
using Hasana.Application.Settings;
using Hasana.Domain.Inbox;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Agents;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>Starts each test of what push sends with Mona and Huda in Art, one task of Mona's in its project, and push on for Huda's phone.</summary>
public abstract class PushTestsBase(PostgresContainer postgres) : IAsyncLifetime
{
    private protected static readonly TimeSpan MINUTE = TimeSpan.FromMinutes(1);
    private protected static readonly TimeSpan SECOND = TimeSpan.FromSeconds(1);

    private protected static CancellationToken Ct => TestContext.Current.CancellationToken;

    private protected FakePushDevice Phone { get; } = new();

    private protected TestWorkspace Workspace { get; private set; } = null!;

    private protected TestWorkspace.Member Mona { get; private set; } = null!;

    private protected TestWorkspace.Member Huda { get; private set; } = null!;

    private protected long ArtId { get; private set; }

    private protected long ProjectId { get; private set; }

    private protected long TaskId { get; private set; }

    private protected IInboxService HudaInbox => Workspace.Server.Api<IInboxService>(Huda.Browser);

    private protected INoticeChoiceService HudaChoices => Workspace.Server.Api<INoticeChoiceService>(Huda.Browser);

    private protected ICommentService MonaComments => Workspace.Server.Api<ICommentService>(Mona.Browser);

    private protected FakePushService Service => Workspace.Server.Push;

    public async ValueTask InitializeAsync()
    {
        Workspace = await TestWorkspace.StartIsolatedAsync(postgres, IsolatedServer.WebOnHttps);
        ArtId = await Workspace.CreateTeamAsync("Art");
        Mona = await Workspace.AddPersonToAsync("Mona Al-Saud", (ArtId, TeamRole.Member));
        Huda = await Workspace.AddPersonToAsync("Huda Karim", (ArtId, TeamRole.Member));
        ProjectId = await Mona.CreateProjectAsync("Spring release", ArtId);
        TaskId = await Mona.QuickAddAsync(ProjectId, "Sketch the hero");
        await PushOf(Huda).TurnOnAsync(Phone.Form, Ct);
    }

    public async ValueTask DisposeAsync()
    {
        Phone.Dispose();
        await Workspace.DisposeAsync();
    }

    private protected static string Of(JsonObject message, string part) => message[part]!.GetValue<string>();

    /// <summary><paramref name="text" /> without the marks that keep names apart from the words around them.</summary>
    private protected static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private protected IPushDeviceService PushOf(TestWorkspace.Member member) => Workspace.Server.Api<IPushDeviceService>(member.Browser);

    private protected Task ChooseAsync(NoticeTopic topic, bool isOn) => HudaChoices.SetAsync(new NoticeChoiceForm { Topic = topic, IsOn = isOn }, Ct);

    /// <summary>Has the workspace admin change the organisation settings.</summary>
    private protected async Task ChangeSettingsAsync(Action<OrganisationSettingsForm> change)
    {
        IOrganisationSettingsService settings = Workspace.Server.Api<IOrganisationSettingsService>(Workspace.Admin.Browser);
        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        change(form);
        await settings.ChangeAsync(form, Ct);
    }

    private protected Task<long> MentionHudaAsync(string words, long? taskId = null) =>
        MonaComments.AddCommentAsync(new NewCommentForm { TaskId = taskId ?? TaskId, Body = $"{words} [@x](hasana:person/{Huda.Id})" }, Ct);

    /// <summary>Has Huda see, archive or snooze the Inbox item, as <paramref name="dealt" /> says.</summary>
    private protected Task DealWithAsync(long itemId, string dealt) => dealt switch
    {
        "seen" => HudaInbox.MarkSeenAsync(itemId, Ct),
        "archived" => HudaInbox.ArchiveAsync(itemId),
        _ => HudaInbox.SnoozeAsync(new InboxRowPick(itemId, IsGroup: false), SnoozePeriod.ThreeHours),
    };

    /// <summary>Runs <paramref name="act" /> while the install's address is set to <paramref name="address" />.</summary>
    private protected async Task AtAddressAsync(string address, Func<Task> act)
    {
        IConfiguration configuration = Workspace.Server.Services.GetRequiredService<IConfiguration>();
        string? before = configuration[ConfiguredAddress.PUBLIC_URL_KEY];
        try
        {
            configuration[ConfiguredAddress.PUBLIC_URL_KEY] = address;
            await act();
        }
        finally
        {
            configuration[ConfiguredAddress.PUBLIC_URL_KEY] = before;
        }
    }

    /// <summary>Lets <paramref name="time" /> go by and sends what is due then.</summary>
    private protected async Task PassAsync(TimeSpan time)
    {
        Workspace.Server.Clock.Advance(time);
        await Workspace.Server.SendDueNoticesAsync();
    }
}
