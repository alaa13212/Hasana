using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>
///     Portfolios owned by Art, under Studio: Sara leads Studio, Lina leads Art, Mona is a member of Art, Huda works only on Air, whose Private project
///     she alone reads, and Omar belongs to no team.
/// </summary>
public sealed class PortfolioTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _air;
    private long _release;
    private long _secret;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long studio = await _workspace.CreateTeamAsync("Studio");
        _art = await _workspace.CreateTeamAsync("Art", studio);
        _air = await _workspace.CreateTeamAsync("Air");
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (studio, TeamRole.Lead));
        _lina = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _huda = await _workspace.AddPersonToAsync("Huda Karim", (_air, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _release = await _mona.CreateProjectAsync("Spring release", _art);
        _secret = await _huda.CreateProjectAsync("Zeppelin", (_air, ItemVisibility.Private));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task The_owning_teams_lead_or_a_lead_above_creates_a_portfolio_and_a_member_or_outsider_is_refused()
    {
        long byLead = await Portfolios(_lina).CreatePortfolioAsync(NewPortfolio("Launches"), Ct);
        long byLeadAbove = await Portfolios(_sara).CreatePortfolioAsync(NewPortfolio("Programmes"), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioCreationNotAllowed, () => Portfolios(_mona).CreatePortfolioAsync(NewPortfolio("Mine"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioCreationNotAllowed, () => Portfolios(_omar).CreatePortfolioAsync(NewPortfolio("Mine"), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingPortfolioName, () => Portfolios(_lina).CreatePortfolioAsync(NewPortfolio(" "), Ct));
        PortfolioDetail detail = await Portfolios(_omar).GetPortfolioAsync(byLeadAbove, Ct);
        Assert.Equal(("Programmes", ItemVisibility.Public, _art, "Art"), (detail.Name, detail.Visibility, detail.TeamId, detail.TeamName));
        Assert.Equal(["Launches", "Programmes"], (await Portfolios(_omar).GetPortfoliosAsync(Ct)).Where(item => item.Id == byLead || item.Id == byLeadAbove).Select(item => item.Name));
    }

    [Fact]
    public async Task Whoever_works_on_the_owning_teams_projects_lists_a_project_they_may_read_and_listing_grants_and_changes_nothing()
    {
        long portfolio = await CreatePrivateAsync("Launches", _omar.Id);
        long privateArt = await _mona.CreateProjectAsync("Hidden art", (_art, ItemVisibility.Private));

        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release, privateArt), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);

        Assert.Equal([_release, privateArt], (await Portfolios(_mona).GetPortfolioAsync(portfolio, Ct)).Projects.Select(row => row.ProjectId));
        Assert.Equal([_release], (await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).Projects.Select(row => row.ProjectId));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Projects(_omar).GetProjectAsync(new ProjectQuery { ProjectId = privateArt }, Ct));
        Assert.Equal(_art, (await Projects(_mona).GetProjectAsync(new ProjectQuery { ProjectId = privateArt, IsHeaderOnly = true }, Ct)).TeamId);
        Assert.Equal(ProjectActivityKind.Made, Assert.Single(await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_release, Ct)).Kind);
    }

    [Fact]
    public async Task A_project_the_editor_may_not_read_is_refused_and_someone_outside_the_owning_team_may_not_change_the_portfolio()
    {
        long portfolio = await CreateAsync("Launches");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _secret), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => Portfolios(_huda).ChangeItemsAsync(Adding(portfolio, _secret), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed,
            () => Portfolios(_omar).RenameAsync(new PortfolioNameForm { PortfolioId = portfolio, Name = "Mine" }, Ct));
        Assert.Empty((await Portfolios(_lina).GetPortfolioAsync(portfolio, Ct)).Projects);
    }

    [Fact]
    public async Task Removing_takes_a_project_out_and_leaves_it_as_it_was()
    {
        long portfolio = await CreateAsync("Launches");
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);

        await Portfolios(_mona).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = portfolio, RemovedProjectIds = [_release] }, Ct);

        Assert.Empty((await Portfolios(_mona).GetPortfolioAsync(portfolio, Ct)).Projects);
        Assert.Equal("Spring release", (await Projects(_omar).GetProjectAsync(new ProjectQuery { ProjectId = _release, IsHeaderOnly = true }, Ct)).Name);
    }

    [Fact]
    public async Task A_Private_portfolio_is_read_by_admins_the_owning_teams_project_workers_and_its_members_who_may_not_change_it()
    {
        long portfolio = await CreateAsync("Launches");
        await Portfolios(_mona).SetVisibilityAsync(new PortfolioVisibilityForm { PortfolioId = portfolio, Visibility = ItemVisibility.Private }, Ct);
        await Portfolios(_mona).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct);

        foreach (TestWorkspace.Member reader in new[] { _workspace.Admin, _sara, _lina, _mona, _omar })
            Assert.Equal("Launches", (await Portfolios(reader).GetPortfolioAsync(portfolio, Ct)).Name);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Portfolios(_huda).GetPortfolioAsync(portfolio, Ct));
        Assert.DoesNotContain(await Portfolios(_huda).GetPortfoliosAsync(Ct), item => item.Id == portfolio);
        Assert.False((await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).CanEdit);
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => Portfolios(_omar).ChangeItemsAsync(Adding(portfolio, _release), Ct));
        Assert.Equal(["Omar Haddad"], (await Portfolios(_mona).GetPortfolioAsync(portfolio, Ct)).Members.Select(member => member.Name));
    }

    [Fact]
    public async Task A_newly_added_Portfolio_member_is_told_once_and_the_one_adding_is_not()
    {
        long portfolio = await CreatePrivateAsync("Launches", _huda.Id);
        await Portfolios(_mona).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct);
        await Portfolios(_mona).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct);
        await Portfolios(_mona).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _mona.Id }, Ct);

        Assert.Equal((1, 1, 0), (await _workspace.ToldAsync(_omar, NoticeKind.AddedToPortfolio), await _workspace.ToldAsync(_huda, NoticeKind.AddedToPortfolio),
            await _workspace.ToldAsync(_mona, NoticeKind.AddedToPortfolio)));
        IReadOnlyList<InboxItemView> activity = await _workspace.Server.Api<IInboxService>(_omar.Browser).GetItemsAsync(InboxQueue.Activity, Ct);
        InboxItemView told = Assert.Single(activity, item => item.Kind == NoticeKind.AddedToPortfolio);
        Assert.Equal(("Mona Al-Saud added you to the portfolio \u2068Launches\u2069", (long?)portfolio), (told.Text.Replace("\u2068Mona Al-Saud\u2069", "Mona Al-Saud"), told.PortfolioId));
    }

    [Fact]
    public async Task Two_editors_adding_the_same_member_and_project_at_once_list_each_once_and_tell_the_member_once()
    {
        long portfolio = await CreatePrivateAsync("Launches");

        await Task.WhenAll(
            Portfolios(_mona).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct),
            Portfolios(_lina).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct),
            Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct),
            Portfolios(_lina).ChangeItemsAsync(Adding(portfolio, _release), Ct));

        PortfolioDetail detail = await Portfolios(_mona).GetPortfolioAsync(portfolio, Ct);
        Assert.Equal((1, 1, 1), (detail.Members.Count, detail.Projects.Count, await _workspace.ToldAsync(_omar, NoticeKind.AddedToPortfolio)));
    }

    [Fact]
    public async Task A_removed_member_loses_sight_of_the_Private_portfolio_and_its_notice()
    {
        long portfolio = await CreatePrivateAsync("Launches", _omar.Id);

        await Portfolios(_mona).RemoveMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Portfolios(_omar).GetPortfolioAsync(portfolio, Ct));
        Assert.Equal(0, await _workspace.ToldAsync(_omar, NoticeKind.AddedToPortfolio));
    }

    [Fact]
    public async Task A_Delivery_row_shows_progress_status_and_a_late_finish_and_a_Backlog_row_its_open_count_throughput_and_oldest_item()
    {
        long portfolio = await CreateAsync("Launches");
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);
        long done = await _mona.QuickAddAsync(_release, "Done");
        await _mona.QuickAddAsync(_release, "Open");
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = done, Name = "Part" }, Ct);
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = done, Status = WorkStatus.Done }, Ct);
        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _release, Title = "Week", Value = StatusUpdateValue.AtRisk }, Ct);
        DateOnly finish = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);
        await Projects(_mona).SetDatesAsync(new ProjectDatesForm { ProjectId = _release, TargetFinish = new DateUpdate(finish) }, Ct);
        long oldest = await _mona.QuickAddAsync(backlog, "Oldest");
        await _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = await _mona.QuickAddAsync(backlog, "Swept"), Status = WorkStatus.Done }, Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release, backlog), Ct);
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(3));

        PortfolioDetail detail = await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct);

        ProjectHeadline delivery = detail.Projects[0].Headline;
        Assert.Equal((ProjectKind.Delivery, 2, 1, (StatusUpdateValue?)StatusUpdateValue.AtRisk, (DateOnly?)finish, true),
            (delivery.Kind, delivery.TaskCount, delivery.CompletedTaskCount, delivery.Status.Value, delivery.TargetFinish, delivery.IsLate));
        ProjectHeadline chores = detail.Projects[1].Headline;
        Assert.Equal((ProjectKind.Backlog, new BacklogHealth(1, new OldestOpenTask(3, oldest, "Oldest"), 1, 14)), (chores.Kind, chores.Backlog));
        Assert.Equal(await HealthOfAsync(_omar, backlog), chores.Backlog);
    }

    [Fact]
    public async Task A_completed_Delivery_project_is_marked_so_the_page_can_fold_it_away()
    {
        long portfolio = await CreateAsync("Launches");
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);

        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = _release, Title = "Done", Value = StatusUpdateValue.Complete }, Ct);

        Assert.True(Assert.Single((await Portfolios(_mona).GetPortfolioAsync(portfolio, Ct)).Projects).Headline.IsCompleted);
    }

    [Fact]
    public async Task Overview_lists_the_readable_portfolios_listing_the_project_and_shares_the_rows_headline()
    {
        long open = await CreateAsync("Launches");
        long closed = await CreatePrivateAsync("Board only");
        await Portfolios(_mona).ChangeItemsAsync(Adding(open, _release), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(closed, _release), Ct);

        ProjectOverview overview = await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetOverviewAsync(_release, Ct);

        Assert.Equal(["Launches"], overview.Portfolios.Select(portfolio => portfolio.Name));
        Assert.Equal(Assert.Single((await Portfolios(_omar).GetPortfolioAsync(open, Ct)).Projects).Headline, overview.Headline);
        Assert.Equal(["Board only", "Launches"], (await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_release, Ct)).Portfolios.Select(portfolio => portfolio.Name));
    }

    [Fact]
    public async Task A_portfolio_Mention_shows_its_name_to_a_reader_and_a_private_portfolio_to_anyone_else()
    {
        long portfolio = await CreatePrivateAsync("Launches");
        string text = $"See [x](hasana:portfolio/{portfolio})";

        await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).DescribeProjectAsync(new ProjectDescriptionForm { ProjectId = _release, Description = text }, Ct);

        string seen = (await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_release, Ct)).DescriptionHtml;
        string hidden = (await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetOverviewAsync(_release, Ct)).DescriptionHtml;

        Assert.Contains("Launches", seen);
        Assert.Contains(PortfolioLink.PathOf(portfolio), seen);
        Assert.DoesNotContain("Launches", hidden);
        Assert.Contains("mention-private", hidden);
    }

    [Fact]
    public async Task Changing_what_a_portfolio_lists_reaches_a_reader_watching_it()
    {
        long portfolio = await CreateAsync("Launches");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, portfolio), signal.SignalAsync);

        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);

        await signal.WaitAsync();
        Assert.Single((await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).Projects);
    }

    [Fact]
    public async Task A_listed_project_made_Public_reaches_a_reader_watching_the_portfolio_who_then_sees_its_row()
    {
        long portfolio = await CreateAsync("Launches");
        long hiddenArt = await _mona.CreateProjectAsync("Hidden art", (_art, ItemVisibility.Private));
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, hiddenArt), Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, portfolio), signal.SignalAsync);

        await Projects(_mona).SetVisibilityAsync(new ProjectVisibilityForm { ProjectId = hiddenArt, Visibility = ItemVisibility.Public }, Ct);

        await signal.WaitAsync();
        Assert.Equal([hiddenArt], (await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).Projects.Select(row => row.ProjectId));
    }

    [Fact]
    public async Task Being_added_as_a_Project_member_of_a_listed_project_reaches_the_portfolio_the_new_member_watches()
    {
        long portfolio = await CreateAsync("Launches");
        long hiddenArt = await _mona.CreateProjectAsync("Hidden art", (_art, ItemVisibility.Private));
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, hiddenArt), Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, portfolio), signal.SignalAsync);

        await Projects(_mona).AddMemberAsync(new ProjectMemberForm { ProjectId = hiddenArt, PersonId = _omar.Id }, Ct);

        await signal.WaitAsync();
        Assert.Equal([hiddenArt], (await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).Projects.Select(row => row.ProjectId));
    }

    [Theory]
    [InlineData("rename")]
    [InlineData("visibility")]
    [InlineData("member")]
    [InlineData("delete")]
    public async Task A_change_to_a_portfolio_reaches_the_Overview_of_a_project_it_lists(string change)
    {
        long portfolio = await CreatePrivateAsync("Launches");
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _release), signal.SignalAsync);

        await (change switch
        {
            "rename" => Portfolios(_mona).RenameAsync(new PortfolioNameForm { PortfolioId = portfolio, Name = "Spring launches" }, Ct),
            "visibility" => Portfolios(_mona).SetVisibilityAsync(new PortfolioVisibilityForm { PortfolioId = portfolio, Visibility = ItemVisibility.Public }, Ct),
            "member" => Portfolios(_mona).AddMemberAsync(new PortfolioMemberForm { PortfolioId = portfolio, PersonId = _omar.Id }, Ct),
            _ => Portfolios(_lina).DeletePortfolioAsync(portfolio, Ct),
        });

        await signal.WaitAsync();
        long[] shown = change == "delete" ? [] : [portfolio];
        Assert.Equal(shown, (await Overviews(_mona).GetOverviewAsync(_release, Ct)).Portfolios.Select(item => item.Id));
    }

    [Fact]
    public async Task The_portfolio_list_counts_only_the_projects_the_reader_may_read()
    {
        long portfolio = await CreateAsync("Launches");
        long empty = await CreateAsync("Programmes");
        long privateArt = await _mona.CreateProjectAsync("Quiet corner", (_art, ItemVisibility.Private));
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release, privateArt), Ct);

        Assert.Equal((2, 0), (await CountAsync(_mona, portfolio), await CountAsync(_mona, empty)));
        Assert.Equal(1, await CountAsync(_omar, portfolio));

        async Task<int?> CountAsync(TestWorkspace.Member reader, long id) => (await Portfolios(reader).GetPortfoliosAsync(Ct)).Single(item => item.Id == id).Rollup?.ProjectCount;
    }

    [Fact]
    public async Task The_owning_teams_lead_a_lead_above_or_an_admin_deletes_a_portfolio_leaving_its_projects_and_a_member_is_refused()
    {
        long first = await CreateAsync("Launches");
        long second = await CreateAsync("Programmes");
        long third = await CreateAsync("Archive");
        await Portfolios(_mona).ChangeItemsAsync(Adding(first, _release), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioDeleteNotAllowed, () => Portfolios(_mona).DeletePortfolioAsync(first, Ct));
        await Portfolios(_lina).DeletePortfolioAsync(first, Ct);
        await Portfolios(_sara).DeletePortfolioAsync(second, Ct);
        await Portfolios(_workspace.Admin).DeletePortfolioAsync(third, Ct);

        Assert.DoesNotContain(await Portfolios(_lina).GetPortfoliosAsync(Ct), item => item.Id == first || item.Id == second || item.Id == third);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Portfolios(_lina).GetPortfolioAsync(first, Ct));
        Assert.Equal("Spring release", (await Projects(_mona).GetProjectAsync(new ProjectQuery { ProjectId = _release, IsHeaderOnly = true }, Ct)).Name);
    }

    [Fact]
    public async Task A_portfolio_nests_in_many_parents_and_one_listing_itself_at_any_depth_is_refused()
    {
        long programme = await CreateAsync("Programme");
        long launches = await CreateAsync("Launches");
        long spring = await CreateAsync("Spring");
        long deep = await CreateAsync("Deep");
        await Portfolios(_mona).ChangeItemsAsync(Nesting(programme, launches), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Nesting(spring, launches), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Nesting(launches, deep), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioCycle, () => Portfolios(_mona).ChangeItemsAsync(Nesting(programme, programme), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioCycle, () => Portfolios(_mona).ChangeItemsAsync(Nesting(deep, programme), Ct));
        Assert.Equal([launches], (await Portfolios(_omar).GetPortfolioAsync(programme, Ct)).Portfolios.Select(row => row.PortfolioId));
        Assert.Equal([launches], (await Portfolios(_omar).GetPortfolioAsync(spring, Ct)).Portfolios.Select(row => row.PortfolioId));
        Assert.Empty((await Portfolios(_omar).GetPortfolioAsync(deep, Ct)).Portfolios);
    }

    [Fact]
    public async Task Nesting_a_portfolio_the_editor_may_not_read_is_refused_and_removing_one_leaves_it_as_it_was()
    {
        long programme = await CreateAsync("Programme");
        long launches = await CreateAsync("Launches");
        TestWorkspace.Member airLead = await _workspace.AddPersonToAsync("Rami Saleh", (_air, TeamRole.Lead));
        long hidden = await Portfolios(airLead).CreatePortfolioAsync(
            new NewPortfolioForm { Name = "Air board", TeamId = _air, Visibility = ItemVisibility.Private }, Ct);
        await Portfolios(_mona).ChangeItemsAsync(Nesting(programme, launches), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Portfolios(_mona).ChangeItemsAsync(Nesting(programme, hidden), Ct));
        await Portfolios(_mona).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = programme, RemovedPortfolioIds = [launches] }, Ct);

        Assert.Empty((await Portfolios(_mona).GetPortfolioAsync(programme, Ct)).Portfolios);
        Assert.Equal("Launches", (await Portfolios(_mona).GetPortfolioAsync(launches, Ct)).Name);
    }

    [Fact]
    public async Task A_portfolio_summary_names_its_owner_to_a_reader_and_is_refused_to_anyone_else()
    {
        long board = await CreatePrivateAsync("Board only");

        PortfolioSummary summary = await Portfolios(_mona).GetPortfolioSummaryAsync(board, Ct);

        Assert.Equal(("Board only", ItemVisibility.Private, _art), (summary.Name, summary.Visibility, summary.TeamId));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPortfolio, () => Portfolios(_huda).GetPortfolioSummaryAsync(board, Ct));
    }

    [Fact]
    public async Task Two_editors_nesting_two_portfolios_in_each_other_at_once_leave_one_nesting()
    {
        long programme = await CreateAsync("Programme");
        long launches = await CreateAsync("Launches");

        Task[] both = [Portfolios(_mona).ChangeItemsAsync(Nesting(programme, launches), Ct), Portfolios(_lina).ChangeItemsAsync(Nesting(launches, programme), Ct)];
        await Task.WhenAll(both.Select(change => change.ContinueWith(_ => { }, Ct, TaskContinuationOptions.None, TaskScheduler.Default)));

        Assert.Equal(1, both.Count(change => change.IsCompletedSuccessfully));
        int nestings = (await Portfolios(_mona).GetPortfolioAsync(programme, Ct)).Portfolios.Count + (await Portfolios(_mona).GetPortfolioAsync(launches, Ct)).Portfolios.Count;
        Assert.Equal(1, nestings);
    }

    [Fact]
    public async Task A_nested_row_rolls_up_the_readable_projects_at_any_depth_once_each_and_hidden_items_are_only_counted()
    {
        long programme = await CreateAsync("Programme");
        long launches = await CreateAsync("Launches");
        long spring = await CreateAsync("Spring");
        long board = await CreatePrivateAsync("Board only");
        long autumn = await _mona.CreateProjectAsync("Autumn release", _art);
        long hiddenArt = await _mona.CreateProjectAsync("Hidden art", (_art, ItemVisibility.Private));
        long boardProject = await _mona.CreateProjectAsync("Board project", _art);
        DateOnly today = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);
        await PostAsync(_release, StatusUpdateValue.OnTrack);
        await FinishAsync(_release, today.AddDays(10));
        await PostAsync(autumn, StatusUpdateValue.AtRisk);
        await FinishAsync(autumn, today.AddDays(40));
        await PostAsync(hiddenArt, StatusUpdateValue.OffTrack);
        await FinishAsync(hiddenArt, today.AddDays(90));
        await PostAsync(boardProject, StatusUpdateValue.OffTrack);
        await FinishAsync(boardProject, today.AddDays(120));
        await Portfolios(_mona).ChangeItemsAsync(Nesting(programme, launches), Ct);
        await Portfolios(_mona).ChangeItemsAsync(new PortfolioItemsForm { PortfolioId = launches, AddedProjectIds = [_release], AddedPortfolioIds = [spring, board] }, Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(spring, _release, autumn, hiddenArt), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(board, boardProject), Ct);

        PortfolioRollup seenByOmar = Assert.Single((await Portfolios(_omar).GetPortfolioAsync(programme, Ct)).Portfolios).Rollup;
        PortfolioRollup seenByMona = Assert.Single((await Portfolios(_mona).GetPortfolioAsync(programme, Ct)).Portfolios).Rollup;

        Assert.Equal((1, 1, 0, today.AddDays(40)), Said(seenByOmar));
        Assert.Equal((1, 1, 2, today.AddDays(120)), Said(seenByMona));
        PortfolioDetail launchesForOmar = await Portfolios(_omar).GetPortfolioAsync(launches, Ct);
        Assert.Equal([spring], launchesForOmar.Portfolios.Select(row => row.PortfolioId));
        Assert.Equal(1, launchesForOmar.HiddenItemCount);
        Assert.Equal(1, (await Portfolios(_omar).GetPortfolioAsync(spring, Ct)).HiddenItemCount);
        Assert.Equal(0, (await Portfolios(_mona).GetPortfolioAsync(launches, Ct)).HiddenItemCount);

        static (int, int, int, DateOnly?) Said(PortfolioRollup rollup) => (rollup.OnTrackCount, rollup.AtRiskCount, rollup.OffTrackCount, rollup.LatestFinish);
    }

    [Fact]
    public async Task An_item_moves_among_projects_and_portfolios_for_every_reader_and_whoever_may_not_change_the_portfolio_is_refused()
    {
        long portfolio = await CreateAsync("Launches");
        long autumn = await _mona.CreateProjectAsync("Autumn release", _art);
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, autumn), Ct);
        PortfolioDetail before = await Portfolios(_mona).GetPortfolioAsync(portfolio, Ct);
        long last = before.Projects.Single(row => row.ProjectId == before.Projects[^1].ProjectId).ItemId;
        MovePortfolioItemForm toTop = new() { PortfolioId = portfolio, ItemId = last, BeforeItemId = before.Projects[0].ItemId };

        await TestWorkspace.AssertRefusedAsync(Refusal.PortfolioChangeNotAllowed, () => Portfolios(_omar).MoveItemAsync(toTop, Ct));
        await Portfolios(_mona).MoveItemAsync(toTop, Ct);

        Assert.Equal(before.Projects.Reverse().Select(row => row.ProjectId), (await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).Projects.Select(row => row.ProjectId));
        await Portfolios(_mona).MoveItemAsync(new MovePortfolioItemForm { PortfolioId = portfolio, ItemId = last }, Ct);
        Assert.Equal(before.Projects.Select(row => row.ProjectId), (await Portfolios(_omar).GetPortfolioAsync(portfolio, Ct)).Projects.Select(row => row.ProjectId));
    }

    [Fact]
    public async Task The_list_says_which_portfolios_are_the_readers_own_and_a_row_who_may_change_its_project()
    {
        long portfolio = await CreateAsync("Launches");
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release), Ct);

        Assert.Equal((true, false), (await IsYoursAsync(_mona), await IsYoursAsync(_huda)));
        Assert.Equal((true, false), (await CanEditAsync(_mona), await CanEditAsync(_omar)));

        async Task<bool> IsYoursAsync(TestWorkspace.Member reader) => (await Portfolios(reader).GetPortfoliosAsync(Ct)).Single(item => item.Id == portfolio).IsYours;

        async Task<bool> CanEditAsync(TestWorkspace.Member reader) => Assert.Single((await Portfolios(reader).GetPortfolioAsync(portfolio, Ct)).Projects).CanEdit;
    }

    [Fact]
    public async Task The_timeline_reads_the_dated_Milestones_of_the_listed_projects_a_reader_may_read()
    {
        DateOnly due = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime).AddDays(20);
        long portfolio = await CreateAsync("Launches");
        long hidden = await _mona.CreateProjectAsync("Hidden art", (_art, ItemVisibility.Private));
        await Portfolios(_mona).ChangeItemsAsync(Adding(portfolio, _release, hidden), Ct);
        long beta = await MilestoneAsync(_release, due);
        await MilestoneAsync(_release, null);
        long gold = await MilestoneAsync(hidden, due.AddDays(1));

        Assert.Equal([(_release, beta), (hidden, gold)], await SeenByAsync(_mona));
        Assert.Equal([(_release, beta)], await SeenByAsync(_omar));

        async Task<IEnumerable<(long, long)>> SeenByAsync(TestWorkspace.Member reader) =>
            (await Portfolios(reader).GetMilestonesAsync(portfolio, Ct)).Select(found => (found.ProjectId, found.Milestone.TaskId));

        async Task<long> MilestoneAsync(long projectId, DateOnly? date)
        {
            long task = await _mona.QuickAddAsync(projectId, "Beta");
            await _workspace.Server.Api<ITaskService>(_mona.Browser).SetMilestoneAsync(new MilestoneForm { TaskId = task, IsMilestone = true }, Ct);
            if (date is { } day)
                await _workspace.Server.Api<ITaskDateService>(_mona.Browser).ChangeDatesAsync(ChangeDatesForm.ForDueDate(task, day), Ct);

            return task;
        }
    }

    [Fact]
    public async Task A_Status_update_two_levels_down_reaches_a_reader_watching_the_top_portfolio()
    {
        long programme = await CreateAsync("Programme");
        long launches = await CreateAsync("Launches");
        await Portfolios(_mona).ChangeItemsAsync(Nesting(programme, launches), Ct);
        await Portfolios(_mona).ChangeItemsAsync(Adding(launches, _release), Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, programme), signal.SignalAsync);

        await PostAsync(_release, StatusUpdateValue.AtRisk);

        await signal.WaitAsync();
        Assert.Equal(1, Assert.Single((await Portfolios(_omar).GetPortfolioAsync(programme, Ct)).Portfolios).Rollup.AtRiskCount);
    }

    [Fact]
    public async Task Deleting_a_nested_portfolio_takes_it_out_of_its_parents_and_reaches_a_reader_watching_one()
    {
        long programme = await CreateAsync("Programme");
        long launches = await CreateAsync("Launches");
        await Portfolios(_mona).ChangeItemsAsync(Nesting(programme, launches), Ct);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Portfolio, programme), signal.SignalAsync);

        await Portfolios(_lina).DeletePortfolioAsync(launches, Ct);

        await signal.WaitAsync();
        PortfolioDetail detail = await Portfolios(_omar).GetPortfolioAsync(programme, Ct);
        Assert.Equal((0, 0), (detail.Portfolios.Count, detail.HiddenItemCount));
    }

    private NewPortfolioForm NewPortfolio(string name) => new() { Name = name, TeamId = _art };

    private Task<long> CreateAsync(string name) => Portfolios(_lina).CreatePortfolioAsync(NewPortfolio(name), Ct);

    private Task<long> CreatePrivateAsync(string name, params long[] memberIds) =>
        Portfolios(_lina).CreatePortfolioAsync(new NewPortfolioForm { Name = name, TeamId = _art, Visibility = ItemVisibility.Private, MemberIds = memberIds }, Ct);

    private static PortfolioItemsForm Adding(long portfolioId, params long[] projectIds) => new() { PortfolioId = portfolioId, AddedProjectIds = projectIds };

    private static PortfolioItemsForm Nesting(long portfolioId, params long[] portfolioIds) => new() { PortfolioId = portfolioId, AddedPortfolioIds = portfolioIds };

    private Task PostAsync(long projectId, StatusUpdateValue value) =>
        _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm { ProjectId = projectId, Title = "Week", Value = value }, Ct);

    private Task FinishAsync(long projectId, DateOnly targetFinish) =>
        Projects(_mona).SetDatesAsync(new ProjectDatesForm { ProjectId = projectId, TargetFinish = new DateUpdate(targetFinish) }, Ct);

    private IPortfolioService Portfolios(TestWorkspace.Member member) => _workspace.Server.Api<IPortfolioService>(member.Browser);

    private IProjectOverviewService Overviews(TestWorkspace.Member member) => _workspace.Server.Api<IProjectOverviewService>(member.Browser);

    private async Task<BacklogHealth?> HealthOfAsync(TestWorkspace.Member member, long projectId) => (await Overviews(member).GetOverviewAsync(projectId, Ct)).Headline?.Backlog;

    private IProjectService Projects(TestWorkspace.Member member) => _workspace.Server.Api<IProjectService>(member.Browser);
}
