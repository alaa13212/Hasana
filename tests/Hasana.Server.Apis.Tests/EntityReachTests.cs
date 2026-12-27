using Hasana.Domain.Pins;
using Hasana.Application.Pins;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Settings;
using Hasana.Application.Teams;
using Hasana.Application.Views;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.LiveUpdates;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Application.Reviews;

namespace Hasana.Server.Apis.Tests;

/// <summary>Every entity of the model says what its change reaches, and the ones whose change once left a watched screen stale reach it.</summary>
public sealed class EntityReachTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private StudioCast _cast = null!;

    private TestWorkspace Workspace => _cast.Workspace;

    public async ValueTask InitializeAsync() => _cast = await StudioCast.StartAsync(postgres);

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Every_entity_of_the_model_has_a_rule_or_is_stated_to_reach_nothing()
    {
        await using HasanaDbContext db = Workspace.Server.OpenDatabase();

        string[] unstated = db.Model.GetEntityTypes().Select(entity => entity.ClrType).Distinct().Where(entity => !EntityReach.IsStated(entity)).Select(entity => entity.Name).Order().ToArray();

        Assert.True(unstated.Length == 0, $"EntityReach does not say what a change of these reaches in live updates: {string.Join(", ", unstated)}");
    }

    [Fact]
    public async Task Pinning_and_unpinning_a_project_reaches_the_persons_other_tabs()
    {
        ChangeSignal onList = new();
        ChangeSignal onProject = new();
        IChangeFeed feed = Workspace.Server.ChangeFeed(_cast.Mona.Browser);
        await using IAsyncDisposable listWatch = await feed.WatchAsync(LiveItem.ProjectList, onList.SignalAsync);
        await using IAsyncDisposable projectWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _cast.ProjectId), onProject.SignalAsync);

        await _cast.Mona.Pins.PinAsync(NewPinForm.OfProject(_cast.ProjectId), Ct);
        await onList.WaitAsync();
        await onProject.WaitAsync();
        await _cast.Mona.Pins.UnpinAsync(new PinSubject(PinKind.Project, _cast.ProjectId), Ct);
        await onList.WaitAsync();
        await onProject.WaitAsync();
    }

    [Fact]
    public async Task A_changed_member_capacity_reaches_the_Intakes_and_a_changed_completion_window_the_Backlogs()
    {
        await using TestWorkspace workspace = await TestWorkspace.StartAloneAsync(postgres);
        long team = await workspace.CreateTeamAsync("Art");
        TestWorkspace.Member sara = await workspace.AddPersonToAsync("Sara Nasser", (team, TeamRole.Member));
        long backlog = await sara.CreateBacklogAsync("Chores", team);
        ChangeSignal onIntake = new();
        ChangeSignal onBacklog = new();
        IChangeFeed feed = workspace.Server.ChangeFeed(sara.Browser);
        await using IAsyncDisposable intakeWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Intake, team), onIntake.SignalAsync);
        await using IAsyncDisposable backlogWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, backlog), onBacklog.SignalAsync);
        IOrganisationSettingsService settings = workspace.Server.Api<IOrganisationSettingsService>(workspace.Admin.Browser);

        OrganisationSettingsForm form = (await settings.GetAsync(Ct)).ToForm();
        form.MemberCapacity++;
        await settings.ChangeAsync(form, Ct);
        await onIntake.WaitAsync();
        await onBacklog.AssertNoneAsync();

        form = (await settings.GetAsync(Ct)).ToForm();
        form.BacklogCompletionWindowDays++;
        await settings.ChangeAsync(form, Ct);
        await onBacklog.WaitAsync();
        await onIntake.AssertNoneAsync();
    }

    [Fact]
    public async Task A_renamed_deliverable_kind_reaches_a_member_watching_a_task_that_shows_it()
    {
        DeliverableKindForm figma = new() { TeamId = _cast.ArtId, Name = "Figma file" };
        await _cast.Lina.Teams.SaveDeliverableKindAsync(figma, Ct);
        figma.Id = (await _cast.Lina.Teams.GetPoliciesAsync(_cast.ArtId, Ct)).DeliverableKinds.Single(kind => kind.Name == "Figma file").Id;
        DeliverableForm asked = new() { KindId = figma.Id, Link = "https://www.figma.com/file/abc123/hero", ReviewerIds = [_cast.Huda.Id] };
        await _cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _cast.TaskId, Deliverables = [asked] }, Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(_cast.Huda.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _cast.TaskId), signal.SignalAsync);
        await signal.DrainAsync();

        figma.Name = "Design file";
        await _cast.Lina.Teams.SaveDeliverableKindAsync(figma, Ct);

        await signal.WaitAsync();
    }

    [Fact]
    public async Task A_view_saved_for_a_project_an_Intake_and_a_personal_page_reaches_those_watching_the_page()
    {
        await AssertSavingReachesAsync(new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = _cast.ProjectId }, new LiveItem(LiveItemKind.Project, _cast.ProjectId));
        await AssertSavingReachesAsync(new SavedViewTarget { Page = SavedViewPage.Intake, TeamId = _cast.ArtId }, new LiveItem(LiveItemKind.Intake, _cast.ArtId));
        await AssertSavingReachesAsync(new SavedViewTarget { Page = SavedViewPage.MyTasks }, new LiveItem(LiveItemKind.MyWork, _cast.Lina.Id));
        await AssertSavingReachesAsync(new SavedViewTarget { Page = SavedViewPage.Inbox }, new LiveItem(LiveItemKind.Inbox, _cast.Lina.Id));
    }

    private async Task AssertSavingReachesAsync(SavedViewTarget page, LiveItem reached)
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Workspace.Server.ChangeFeed(_cast.Lina.Browser).WatchAsync(reached, signal.SignalAsync);

        await Workspace.Server.Api<ISavedViewService>(_cast.Lina.Browser).SaveDefaultAsync(new SaveDefaultForm { Target = page, Settings = new SavedViewSettings() }, Ct);

        await signal.WaitAsync();
    }
}
