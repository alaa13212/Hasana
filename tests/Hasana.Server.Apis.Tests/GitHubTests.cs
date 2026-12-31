using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Hasana.Application.Activity;
using Hasana.Application.ActivityGrids;
using Hasana.Application.GitHub;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.Tasks;
using Hasana.Application.Teams;
using Hasana.Domain.GitHub;
using Hasana.Domain.Inbox;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.GitHub;
using Hasana.Server.Apis.Extensions;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ActivityKind = Hasana.Domain.Activity.ActivityKind;

namespace Hasana.Server.Apis.Tests;

/// <summary>Pull request deliverables against a GitHub faked at the edge, its webhooks delivered in recorded payloads.</summary>
public sealed class GitHubTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string REQUEST_APPROVAL = "request_approval";

    private static readonly ActorSummary BY_GITHUB = new(null, "GitHub", ActorKind.GitHub);
    private static readonly object[] POSTER = [new { name = "poster.txt", contentBase64 = "SGVsbG8=" }];

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _lead = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private long _art;
    private long _project;
    private long _task;
    private long _pullKind;

    private FakeGitHub GitHub => _workspace.Server.GitHub;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres, ServerKind.WebAndWorkers);
        _art = await _workspace.CreateTeamAsync("Art");
        _lead = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Lead));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Build the hero");
        await _lead.AssignAsync(_task, _mona.Id);
        _pullKind = await _workspace.KindIdAsync(_art, DeliverableCarries.PullRequest);
        await _workspace.TurnOnPullRequestKindAsync(_art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_workspace_admin_connects_an_app_by_its_keys_and_nobody_else_may()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Settings(_lead).GetSettingsAsync(Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.NotWorkspaceAdmin, () => Settings(_lead).SaveKeysAsync(Keys(), Ct));
        GitHub.ShouldRefuseKeys = true;
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubKeysRefused, () => Settings(_workspace.Admin).SaveKeysAsync(Keys(), Ct));
        GitHub.ShouldRefuseKeys = false;

        GitHubSettings settings = await ConnectAsync();

        Assert.Equal((GitHubConnection.PUBLIC_SERVER, FakeGitHub.APP_ID, FakeGitHub.SLUG, false),
            (settings.App!.ServerAddress, settings.App.AppId, settings.App.Slug, settings.App.ShouldCountBotReviews));
        Assert.EndsWith(GitHubRoutes.WEBHOOKS, settings.WebhookAddress);
        Assert.Null((await Settings(_workspace.Admin).DisconnectAsync(Ct)).App);
    }

    [Theory]
    [InlineData("https://github.example.com/admin?a=")]
    [InlineData("https://github.example.com/#")]
    [InlineData("https://user@github.example.com")]
    public async Task A_server_address_with_more_than_scheme_host_and_port_is_refused_and_never_called(string server)
    {
        IGitHubService service = Settings(_workspace.Admin);

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGitHubAddress, () => service.SaveKeysAsync(Keys(server), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGitHubAddress, () => service.StartManifestAsync(new GitHubManifestForm { ServerAddress = server }, Ct));

        Assert.Equal(0, GitHub.Calls);
    }

    [Fact]
    public async Task A_server_on_an_internal_address_is_connected_by_its_bare_address()
    {
        GitHubSettings settings = await Settings(_workspace.Admin).SaveKeysAsync(Keys(" HTTP://10.0.0.5:8080/ "), Ct);

        Assert.Equal("http://10.0.0.5:8080", settings.App!.ServerAddress);
    }

    [Fact]
    public async Task A_server_that_answers_with_a_redirect_is_refused_by_its_address()
    {
        GitHub.IsMoved = true;

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidGitHubAddress, () => Settings(_workspace.Admin).SaveKeysAsync(Keys("https://github.example.com"), Ct));

        Assert.Equal(1, GitHub.Calls);
    }

    [Fact]
    public async Task The_manifest_asks_for_read_access_only_and_the_code_GitHub_sends_back_connects_the_app()
    {
        IGitHubService service = Settings(_workspace.Admin);

        GitHubManifest manifest = await service.StartManifestAsync(new GitHubManifestForm { Organisation = "alnoor" }, Ct);

        Assert.StartsWith("https://github.com/organizations/alnoor/settings/apps/new?state=", manifest.PostAddress);
        JsonNode described = JsonNode.Parse(manifest.Manifest)!;
        Assert.Equal("""{"pull_requests":"read","metadata":"read"}""", described["default_permissions"]!.ToJsonString());
        Assert.EndsWith(GitHubRoutes.WEBHOOKS, described["hook_attributes"]!["url"]!.GetValue<string>());

        string state = Uri.UnescapeDataString(manifest.PostAddress.Split("state=")[1]);
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubKeysRefused,
            () => service.CompleteManifestAsync(new GitHubManifestAnswer { Code = FakeGitHub.MANIFEST_CODE, State = state + "x" }, Ct));
        GitHubSettings settings = await service.CompleteManifestAsync(new GitHubManifestAnswer { Code = FakeGitHub.MANIFEST_CODE, State = state }, Ct);
        Assert.Equal(FakeGitHub.SLUG, settings.App!.Slug);
    }

    [Fact]
    public async Task The_pull_request_kind_is_turned_on_only_while_an_app_is_connected_and_offered_only_then()
    {
        DeliverableKindView kind = (await _lead.Teams.GetPoliciesAsync(_art, Ct)).DeliverableKinds.Single(candidate => candidate.Carries == DeliverableCarries.PullRequest);
        Assert.DoesNotContain(kind.Id, (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Kinds.Select(offered => offered.Id));
        await _lead.Teams.SaveDeliverableKindAsync(KindForm(kind, isOffered: false), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubKindNeedsApp, () => _lead.Teams.SaveDeliverableKindAsync(KindForm(kind, isOffered: true), Ct));
        await ConnectAsync();
        await _lead.Teams.SaveDeliverableKindAsync(KindForm(kind, isOffered: true), Ct);

        Assert.Contains(kind.Id, (await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Kinds.Select(offered => offered.Id));
    }

    [Fact]
    public async Task A_pull_request_kind_turned_on_above_is_offered_below_until_a_team_there_turns_it_off()
    {
        await ConnectAsync();
        long studio = await _workspace.CreateTeamAsync("Studio");
        long design = await _workspace.CreateTeamAsync("Design", studio);
        TestWorkspace.Member head = await _workspace.AddPersonToAsync("Dana Omar", (studio, TeamRole.Lead));
        TestWorkspace.Member yara = await _workspace.AddPersonToAsync("Yara Saleh", (design, TeamRole.Lead));
        long task = await yara.QuickAddAsync(await yara.CreateProjectAsync("Autumn release", design), "Draw the logo");
        long above = await _workspace.KindIdAsync(studio, DeliverableCarries.PullRequest);
        await head.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = studio, Id = above, IsOffered = true }, Ct);

        Assert.Contains(above, (await yara.Reviews.GetRequestOptionsAsync(task, Ct)).Kinds.Select(kind => kind.Id));

        long own = await _workspace.KindIdAsync(design, DeliverableCarries.PullRequest);
        await yara.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = design, Id = own, IsOffered = false }, Ct);

        Assert.DoesNotContain((await yara.Reviews.GetRequestOptionsAsync(task, Ct)).Kinds, kind => kind.Carries == DeliverableCarries.PullRequest);
    }

    [Fact]
    public async Task A_link_that_names_no_pull_request_on_the_connected_GitHub_is_refused_saying_why()
    {
        FakePullRequest pull = GitHub.Pull(7);
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubNotConnected, () => RequestAsync(Linked(pull)));
        await ConnectAsync();

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPullRequestAddress, () => RequestAsync(new DeliverableForm { PullRequestUrl = "https://gitlab.com/alnoor/site/pull/7", KindId = _pullKind }));
        Assert.Null((await DetailAsync()).Review);
    }

    [Fact]
    public async Task Everyone_who_reads_the_task_sees_the_pull_request_and_GitHub_approves_it()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        pull.Requested.Add("octocat");
        await RequestAsync(Linked(pull));

        DeliverableView asked = await OnlyAsync(_sara);
        Assert.Equal(("alnoor/site", 7, "Draw the new hero", PullRequestState.Open), (asked.PullRequest!.Repository, asked.PullRequest.Number, asked.PullRequest.Title, asked.PullRequest.State));
        Assert.Equal(["octocat"], asked.PullRequest.RequestedNames);
        Assert.Empty(asked.Reviewers);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);

        pull.Review("octocat", "APPROVED");
        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);

        DeliverableView approved = await OnlyAsync();
        Assert.Equal(ReviewOutcome.Approved, approved.Outcome);
        Assert.Equal(["octocat"], approved.Rounds[^1].GitHubReviews!.Select(review => review.Login));
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
        Assert.Contains(await FeedAsync(), entry => entry.Actor == BY_GITHUB);
        Assert.Equal(BY_GITHUB, Assert.Single(await ItemsAsync(_mona), item => item.Kind == NoticeKind.PullRequestApproved).Actor);
        ActivityGridView grid = await _workspace.Server.Api<IActivityGridService>(_sara.Browser).GetAsync(new ActivityGridQuery { Subject = new ActivityGridSubject(ActivityGridSubjectKind.Project, _project) }, Ct);
        Assert.Equal((FinishedWorkKind.TaskClosed, 1), Assert.Single(grid.Days).Counts.Select(count => (count.Kind, count.Count)).Single());
    }

    [Fact]
    public async Task An_agent_asks_GitHub_for_the_approval_of_an_expected_Pull_request_naming_nobody()
    {
        await ConnectAsync();
        await _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = _task, KindId = _pullKind }, Ct);
        long item = Assert.Single((await DetailAsync()).Expected.Items).Id;
        await using McpClient agent = await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_sara.Browser)).AccessToken);

        await agent.CallOkAsync("request_approval", new { request = new { taskId = _task, items = new[] { new { expectedId = item, pullRequestUrl = GitHub.Pull(7).Url } } } });

        Assert.Equal((ExpectedState.InReview, GitHub.Pull(7).Url), (Assert.Single((await DetailAsync()).Expected.Items).State, (await OnlyAsync()).PullRequest!.Url));
    }

    [Fact]
    public async Task GitHub_decides_an_expected_Pull_request_whoever_becomes_the_assignee()
    {
        await ConnectAsync();
        await _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = _task, KindId = _pullKind }, Ct);
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(new DeliverableForm { ExpectedId = Assert.Single((await DetailAsync()).Expected.Items).Id, PullRequestUrl = pull.Url });

        await _lead.AssignAsync(_task, _sara.Id);
        DeliverableView waiting = await OnlyAsync(_sara);
        Assert.Equal((false, true, ExpectedState.InReview), (waiting.IsStalled, waiting.IsLeftToGitHub, Assert.Single((await DetailAsync()).Expected.Items).State));

        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal(ExpectedState.Delivered, Assert.Single((await DetailAsync()).Expected.Items).State);
    }

    [Fact]
    public async Task An_agent_asks_GitHub_again_for_one_sent_back_while_others_change_the_task()
    {
        long item = await SentBackAsync(GitHub.Pull(7));
        await using McpClient agent = await OpenAgentAsync();
        Task asking = Task.CompletedTask;

        await WhileGitHubAnswersAsync(() => asking = agent.CallOkAsync(REQUEST_APPROVAL, Approval(new { expectedId = item })), () => ExpectAsync("Copy"));

        await asking;
        Assert.Equal(2, (await OnlyAsync()).Rounds.Count);
    }

    [Fact]
    public async Task An_agent_asks_GitHub_again_for_a_pull_request_sent_back_that_stands_for_an_item_without_a_kind()
    {
        await ConnectAsync();
        IExpectedDeliverableService expected = _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser);
        await expected.SaveAsync(new ExpectedDeliverableForm { TaskId = _task, Name = "Page", Approver = ExpectedApprover.Person(_sara.Id) }, Ct);
        long page = Assert.Single((await DetailAsync()).Expected.Items).Id;
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        await _workspace.Server.Api<IExpectedDeliverableService>(_mona.Browser).HandOverAsync(new HandOverForm(new ExpectedDeliverableKey(_task, page), null, (await OnlyAsync()).Id), Ct);
        await AskForChangesAsync(pull);
        Assert.Equal([ExpectedState.SentBack], await StatesAsync());
        await using McpClient agent = await OpenAgentAsync();
        Task asking = Task.CompletedTask;

        await WhileGitHubAnswersAsync(() => asking = agent.CallOkAsync(REQUEST_APPROVAL, Approval(new { expectedId = page })), () => ExpectAsync("Copy"));

        await asking;
        Assert.Equal((2, 7), ((await OnlyAsync()).Rounds.Count, (await OnlyAsync()).PullRequest!.Number));
    }

    [Fact]
    public async Task A_new_round_of_a_pull_request_replaced_while_GitHub_answers_starts_with_nothing_read_of_the_new_one()
    {
        long item = await SentBackAsync(GitHub.Pull(7));
        FakePullRequest second = GitHub.Pull(8);
        Task asking = Task.CompletedTask;

        await WhileGitHubAnswersAsync(() => asking = ResubmitAsync(), async () =>
        {
            await RequestAsync(new DeliverableForm { ExpectedId = item, PullRequestUrl = second.Url });
            await AskForChangesAsync(second);
            second.Title = "Draw the footer";
        });

        await asking;
        DeliverableView again = await OnlyAsync();
        Assert.Equal((3, ReviewOutcome.Pending), (again.Rounds.Count, again.Outcome));
        Assert.Equal((8, "Draw the new hero", false), (again.PullRequest!.Number, again.PullRequest.Title, again.PullRequest.IsUnreadable));
    }

    [Fact]
    public async Task An_agent_is_refused_a_pull_request_that_took_the_place_of_the_one_GitHub_was_asked_about()
    {
        await ConnectAsync();
        long item = await ExpectAsync("Page", _pullKind);
        await RequestAsync(new DeliverableForm { ExpectedId = item, PullRequestUrl = GitHub.Pull(7).Url });
        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        await using McpClient agent = await OpenAgentAsync();
        Task refused = Task.CompletedTask;

        await WhileGitHubAnswersAsync(
            () => refused = agent.AssertRefusedAsync(Refusal.UnknownPullRequest, (REQUEST_APPROVAL, McpClientCalls.Args(Approval(new { expectedId = item })))),
            async () =>
            {
                await RequestAsync(new DeliverableForm { ExpectedId = item, PullRequestUrl = GitHub.Pull(8).Url });
                await _mona.Reviews.CancelRequestAsync(_task, Ct);
            });

        await refused;
        Assert.Equal([ExpectedState.Missing], await StatesAsync());
        Assert.Equal((8, true), ((await OnlyAsync()).PullRequest!.Number, (await OnlyAsync()).IsOver));
    }

    [Fact]
    public async Task An_agent_asks_GitHub_about_several_items_and_sends_a_file_while_others_change_the_task()
    {
        object request = await MixedApprovalAsync();
        await using McpClient agent = await OpenAgentAsync();
        Task asking = Task.CompletedTask;

        await WhileGitHubAnswersAsync(() => asking = agent.CallOkAsync(REQUEST_APPROVAL, request), () => ExpectAsync("Copy"), () => ExpectAsync("Logo"));

        await asking;
        IReadOnlyList<DeliverableView> asked = (await DetailAsync()).Review!.Deliverables;
        Assert.Equal((2, 7), (asked[0].Rounds.Count, asked[0].PullRequest!.Number));
        Assert.Equal(("Second page", 8), (asked[1].Name, asked[1].PullRequest!.Number));
        Assert.Equal(("Poster", "poster.txt"), (asked[2].Name, Assert.Single(asked[2].Rounds[0].Attachments!).Name));
        Assert.Equal([ExpectedState.InReview, ExpectedState.InReview, ExpectedState.InReview, ExpectedState.Missing, ExpectedState.Missing], await StatesAsync());
    }

    [Fact]
    public async Task A_pull_request_GitHub_does_not_know_leaves_nothing_an_agent_sent_with_it_asked_or_stored()
    {
        object request = await MixedApprovalAsync();
        GitHub.Pull(8).IsMissing = true;
        await using McpClient agent = await OpenAgentAsync();

        Task refused = agent.AssertRefusedAsync(Refusal.UnknownPullRequest, (REQUEST_APPROVAL, McpClientCalls.Args(request)));
        await CodeWaits.UntilAsync(() =>
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
            return Task.FromResult(refused.IsCompleted);
        });

        await refused;
        await AssertNothingSentAsync();
    }

    [Fact]
    public async Task An_item_no_longer_needed_once_GitHub_answers_leaves_nothing_an_agent_sent_with_it_asked_or_stored()
    {
        object request = await MixedApprovalAsync();
        await using McpClient agent = await OpenAgentAsync();
        long poster = (await DetailAsync()).Expected.Items[2].Id;
        Task refused = Task.CompletedTask;

        await WhileGitHubAnswersAsync(
            () => refused = agent.AssertRefusedAsync(Refusal.ExpectedDeliverableNotNeeded, (REQUEST_APPROVAL, McpClientCalls.Args(request))),
            () => _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser).MarkNotNeededAsync(new NotNeededForm { Expected = new ExpectedDeliverableKey(_task, poster), Reason = "Printed elsewhere" }, Ct));

        await refused;
        await AssertNothingSentAsync();
    }

    [Fact]
    public async Task An_approver_set_while_GitHub_answers_is_who_an_agent_asks()
    {
        await ConnectAsync();
        long page = await ExpectAsync("Page", _pullKind);
        long poster = await ExpectAsync("Poster", await FileKindAsync());
        await using McpClient agent = await OpenAgentAsync();
        Task asking = Task.CompletedTask;

        await WhileGitHubAnswersAsync(
            () => asking = agent.CallOkAsync(REQUEST_APPROVAL, Approval(new { expectedId = page, pullRequestUrl = GitHub.Pull(8).Url }, new { expectedId = poster, files = POSTER })),
            async () =>
            {
                ExpectedDeliverableForm form = ExpectedDeliverableForm.From((await DetailAsync()).Expected.Items[1], _task);
                form.Approver = ExpectedApprover.Person(_lead.Id);
                await _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser).SaveAsync(form, Ct);
            });

        await asking;
        Assert.Equal(_lead.Id, Assert.Single((await DetailAsync()).Review!.Deliverables[1].Reviewers).Person.Id);
    }

    [Fact]
    public async Task An_expected_Pull_request_is_in_review_once_linked_and_delivered_once_GitHub_approves_the_one_that_took_its_place()
    {
        await ConnectAsync();
        IExpectedDeliverableService expected = _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser);
        await expected.SaveAsync(new ExpectedDeliverableForm { TaskId = _task, KindId = _pullKind, Name = "Hero page" }, Ct);
        long item = Assert.Single((await DetailAsync()).Expected.Items).Id;
        FakePullRequest first = GitHub.Pull(7);
        await RequestAsync(new DeliverableForm { ExpectedId = item, PullRequestUrl = first.Url });
        Assert.Equal((ExpectedState.InReview, "Hero page"), (await StateAsync(), (await OnlyAsync()).Name));

        first.State = "CLOSED";
        await DeliverAsync("pull_request.closed", first);
        Assert.Equal(ExpectedState.Missing, await StateAsync());

        FakePullRequest second = GitHub.Pull(8);
        await RequestAsync(new DeliverableForm { ExpectedId = item, PullRequestUrl = second.Url });
        Assert.Equal((ExpectedState.InReview, 8, 2), (await StateAsync(), (await OnlyAsync()).PullRequest!.Number, (await OnlyAsync()).Rounds.Count));

        second.Review("octocat", "APPROVED");
        second.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", second);
        Assert.Equal(ExpectedState.Delivered, await StateAsync());

        async Task<ExpectedState> StateAsync() => Assert.Single((await DetailAsync()).Expected.Items).State;
    }

    [Theory]
    [InlineData("OPEN", false, false)]
    [InlineData("MERGED", false, false)]
    [InlineData("OPEN", true, false)]
    [InlineData("OPEN", true, true)]
    public async Task Linking_an_approved_pull_request_as_the_last_missing_item_completes_or_returns_the_task_at_once(string state, bool isAskedBefore, bool isHandedOff)
    {
        await ConnectAsync();
        TestWorkspace.Member author = isHandedOff ? _lead : _mona;
        if (isHandedOff)
            await HandOffToDesignAsync();

        await _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = _task, KindId = _pullKind, Name = "Hero page" }, Ct);
        long item = Assert.Single((await DetailAsync()).Expected.Items).Id;
        if (isAskedBefore)
        {
            await author.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] }] }, Ct);
            await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id, Round = 1, Verdict = Verdict.Approve }, Ct);
            Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
        }

        FakePullRequest pull = GitHub.Pull(7);
        pull.State = state;
        pull.Decision = "APPROVED";
        await author.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = [new DeliverableForm { ExpectedId = item, PullRequestUrl = pull.Url }] }, Ct);

        TaskDetail detail = await DetailAsync();
        Assert.Equal((isHandedOff ? WorkStatus.InProgress : WorkStatus.Approved, _mona.Id), (detail.Status, detail.Assignee!.Id));
        Assert.Equal(ExpectedState.Delivered, Assert.Single(detail.Expected.Items).State);
    }

    [Fact]
    public async Task The_Author_whom_GitHub_s_approval_returns_the_task_to_is_told_and_follows_it_again()
    {
        await HandOffToDesignAsync();
        await _mona.Followers.UnfollowTaskAsync(_task, Ct);

        await ApproveOnGitHubAsync(_mona, shouldAskSaraToo: true);

        TaskDetail returned = await DetailAsync();
        Assert.Equal((_mona.Id, _art), (returned.Assignee!.Id, returned.AssigneeTeam!.Id));
        Assert.Contains(_mona.Id, returned.Followers.Select(person => person.Id));
        await AssertToldByGitHubAsync(_mona, (NoticeKind.Assigned, _task));
    }

    [Fact]
    public async Task The_Author_is_told_that_GitHub_s_approval_completed_the_task_another_of_theirs_waits_on()
    {
        long waiting = await _mona.QuickAddOwnAsync(_project, "Light the hero");
        await _workspace.Server.Api<IDependencyService>(_mona.Browser)
            .SetDependencyAsync(new DependencyForm { TaskId = waiting, OtherTaskId = _task, Direction = DependencyDirection.BlockedBy }, Ct);

        await ApproveOnGitHubAsync(_mona);

        await AssertToldByGitHubAsync(_mona, (NoticeKind.BlockingTaskCompleted, waiting));
    }

    [Fact]
    public async Task The_Author_is_told_of_a_task_GitHub_s_approval_lands_in_an_Intake_they_lead()
    {
        await HandOffToDesignAsync();
        await _workspace.Admin.Teams.RemoveMemberAsync(_art, _mona.Id, Ct);

        await ApproveOnGitHubAsync(_lead, shouldAskSaraToo: true);

        TaskDetail landed = await _lead.Tasks.GetTaskAsync(_task, Ct);
        Assert.Equal((null, _art), (landed.Assignee, landed.AssigneeTeam!.Id));
        await AssertToldByGitHubAsync(_lead, (NoticeKind.LandedInIntake, _task));
    }

    [Fact]
    public async Task Two_people_and_GitHub_changing_one_task_at_once_lose_no_change()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Decision = "APPROVED";

        await Task.WhenAll(
            _mona.RenameAsync(_task, "Build the villain"),
            _sara.DescribeAsync(_task, "Front and side"),
            DeliverAsync("pull_request_review.submitted", pull));

        TaskDetail detail = await DetailAsync();
        Assert.Equal(("Build the villain", "Front and side", WorkStatus.Approved), (detail.Name, detail.Description, detail.Status));
        IReadOnlyList<ActivityView> feed = await FeedAsync();
        Assert.Equal("Mona Al-Saud", Assert.Single(feed, entry => entry.Kind == ActivityKind.Renamed).Actor.Name);
        Assert.Equal("Sara Nasser", Assert.Single(feed, entry => entry.Kind == ActivityKind.DescriptionChanged).Actor.Name);
        Assert.Contains(feed, entry => entry.Kind == ActivityKind.StatusChanged && entry.Actor == BY_GITHUB);
    }

    [Fact]
    public async Task An_optional_pull_request_closed_unmerged_sends_nothing_back()
    {
        await CloseOptionalAsync();

        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
        Assert.Equal(ReviewOutcome.Rejected, (await DetailAsync()).Review!.Deliverables[0].Outcome);
    }

    [Fact]
    public async Task Connecting_twice_at_once_leaves_one_connection()
    {
        Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(ConnectAsync), TestWorkspace.OutcomeAsync(ConnectAsync));

        Assert.Contains(null, outcomes);
        Assert.All(outcomes, outcome => Assert.True(outcome is null or Refusal.GitHubConnectionChanged));
        Assert.NotNull((await Settings(_workspace.Admin).GetSettingsAsync(Ct)).App);
    }

    [Fact]
    public async Task A_delivery_the_app_did_not_sign_is_turned_away_unread()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Decision = "APPROVED";
        int queries = GitHub.Queries;

        HttpResponseMessage answer = await PostAsync(new Delivery("pull_request_review.submitted", pull, "another secret"));

        Assert.Equal(HttpStatusCode.Unauthorized, answer.StatusCode);
        Assert.Equal(queries, GitHub.Queries);
        Assert.Equal(ReviewOutcome.Pending, (await OnlyAsync()).Outcome);
    }

    [Fact]
    public async Task Changes_requested_send_the_task_back_until_review_is_asked_again_of_who_asked_for_them()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Review("octocat", "CHANGES_REQUESTED");
        pull.Decision = "CHANGES_REQUESTED";
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal((ReviewOutcome.ChangesRequested, WorkStatus.ChangesRequested), ((await OnlyAsync()).Outcome, (await DetailAsync()).Status));

        pull.Requested.Add("hubot");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Single((await OnlyAsync()).Rounds);

        pull.Requested.Add("octocat");
        await Task.WhenAll(DeliverAsync("pull_request_review.submitted", pull), DeliverAsync("pull_request_review.submitted", pull));

        DeliverableView again = await OnlyAsync();
        Assert.Equal((2, true, ReviewOutcome.Pending), (again.Rounds.Count, again.Rounds[^1].IsStartedByGitHub, again.Outcome));
        Assert.Empty(again.Rounds[^1].GitHubReviews!);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task The_Author_may_resubmit_instead_and_the_old_request_for_changes_does_not_send_it_back_again()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        await TestWorkspace.AssertRefusedAsync(Refusal.ReviewStillPending, async () => await ResubmitAsync());
        pull.Review("octocat", "CHANGES_REQUESTED");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal(ReviewOutcome.ChangesRequested, (await OnlyAsync()).Outcome);

        await ResubmitAsync();

        DeliverableView again = await OnlyAsync();
        Assert.Equal((2, ReviewOutcome.Pending), (again.Rounds.Count, again.Outcome));
    }

    [Fact]
    public async Task Closing_unmerged_rejects_reopening_starts_a_round_and_merging_approves_even_over_requested_changes()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.State = "CLOSED";
        await DeliverAsync("pull_request.closed", pull);
        Assert.Equal((ReviewOutcome.Rejected, WorkStatus.ReviewRejected), ((await OnlyAsync()).Outcome, (await DetailAsync()).Status));

        pull.State = "OPEN";
        await DeliverAsync("pull_request.closed", pull);
        Assert.Equal((2, ReviewOutcome.Pending), ((await OnlyAsync()).Rounds.Count, (await OnlyAsync()).Outcome));
        Assert.Null((await OnlyAsync()).PullRequest!.ClosedAt);

        pull.Review("octocat", "CHANGES_REQUESTED");
        pull.Decision = "CHANGES_REQUESTED";
        pull.State = "MERGED";
        await DeliverAsync("pull_request.closed", pull);
        Assert.Equal((ReviewOutcome.Approved, WorkStatus.Approved), ((await OnlyAsync()).Outcome, (await DetailAsync()).Status));
    }

    [Fact]
    public async Task GitHub_is_asked_once_a_round_and_a_merge_ends_its_ask_as_answered()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.State = "CLOSED";
        await DeliverAsync("pull_request.closed", pull);
        pull.State = "OPEN";
        await DeliverAsync("pull_request.closed", pull);
        Assert.Equal([AskEnding.Answered, null], await GitHubAsksAsync());

        pull.State = "MERGED";
        await DeliverAsync("pull_request.closed", pull);

        Assert.Equal([AskEnding.Answered, AskEnding.Answered], await GitHubAsksAsync());
    }

    [Theory]
    [InlineData(null, false, ReviewOutcome.Approved)]
    [InlineData(2, false, ReviewOutcome.Pending)]
    [InlineData(2, true, ReviewOutcome.Approved)]
    public async Task With_no_review_required_on_GitHub_the_number_the_Author_set_counts_approvals_and_bots_only_when_switched_on(int? needed, bool shouldCountBots, ReviewOutcome expected)
    {
        await ConnectAsync();
        await Settings(_workspace.Admin).SwitchBotReviewsAsync(new BotReviewsSwitch { IsOn = shouldCountBots }, Ct);
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm form = Linked(pull);
        form.ApprovalsAsked = needed;
        await RequestAsync(form);

        pull.Review("octocat", "APPROVED");
        pull.BotReview("review-bot", "APPROVED");
        await DeliverAsync("pull_request_review.submitted", pull);

        Assert.Equal(expected, (await OnlyAsync()).Outcome);
    }

    [Fact]
    public async Task Pull_requests_read_together_move_the_Due_date_once()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(new DateOnly(2026, 12, 17)) }, Ct);
        await RequestAsync(Linked(pull), Linked(GitHub.Pull(8)));
        pull.Review("octocat", "CHANGES_REQUESTED");
        pull.Decision = "CHANGES_REQUESTED";
        await AgeReadsAsync();

        await PollAsync();

        Assert.Equal(WorkStatus.ChangesRequested, (await DetailAsync()).Status);
        Assert.Single(await FeedAsync(), entry => entry.Kind == ActivityKind.DueDateExtended);
    }

    [Fact]
    public async Task Where_the_project_requires_merging_an_approved_pull_request_waits_in_review_with_the_Due_date_paused()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequireMergeAsync();
        await _mona.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = _task, Due = new DateUpdate(new DateOnly(2026, 12, 17)) }, Ct);
        await RequestAsync(Linked(pull));

        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);

        TaskDetail waiting = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, true), (waiting.Status, waiting.Pause!.IsAwaitingMerge));
        Assert.True((await OnlyAsync()).PullRequest!.IsAwaitingMerge);

        pull.State = "MERGED";
        await DeliverAsync("pull_request.closed", pull);
        Assert.Equal(WorkStatus.Approved, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_draft_stays_with_its_assignee_and_is_given_its_review_days_when_made_ready()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        pull.IsDraft = true;
        await RequestAsync(Linked(pull));
        DateOnly drafted = (await OnlyAsync()).DueDate!.Value;
        TaskDetail held = await DetailAsync();
        Assert.Equal((WorkStatus.InReview, false), (held.Status, held.Pause is not null));

        _workspace.Server.Clock.Advance(TimeSpan.FromDays(7));
        pull.IsDraft = false;
        await DeliverAsync("pull_request.closed", pull);

        DeliverableView ready = await OnlyAsync();
        Assert.True(ready.DueDate > drafted);
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Open_pull_requests_are_read_again_every_half_hour_for_deliveries_that_never_came()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Decision = "APPROVED";
        await PollAsync();
        Assert.Equal(WorkStatus.InReview, await OnlyRowStatusAsync());

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await PollAsync();

        Assert.Equal(WorkStatus.Approved, await OnlyRowStatusAsync());
    }

    [Fact]
    public async Task Opening_the_task_reads_a_pull_request_last_read_more_than_a_minute_ago()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Title = "Draw the hero again";
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));

        await WaitForAsync(async () => (await OnlyAsync()).PullRequest!.Title == "Draw the hero again", TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData("MERGED", PullRequestState.Merged)]
    [InlineData("CLOSED", PullRequestState.Closed)]
    public async Task A_pull_request_merged_or_closed_after_its_approval_closed_the_task_shows_so_and_changes_neither_the_task_nor_its_Review(string state, PullRequestState shown)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Review("octocat", "APPROVED");
        await DeliverAsync("pull_request_review.submitted", pull);
        TaskDetail closed = await DetailAsync();
        int entries = (await FeedAsync()).Count;
        int notices = (await ItemsAsync(_mona)).Count;
        Assert.Equal((WorkStatus.Approved, PullRequestState.Open), (closed.Status, closed.Review!.Deliverables[0].PullRequest!.State));

        pull.State = state;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await PollAsync();

        await AssertUnchangedAsync(shown);
        int queries = GitHub.Queries;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await PollAsync();
        Assert.Equal(queries, GitHub.Queries);

        pull.State = "OPEN";
        await DeliverAsync("pull_request.closed", pull);
        await AssertUnchangedAsync(PullRequestState.Open);

        async Task AssertUnchangedAsync(PullRequestState expected)
        {
            TaskDetail after = await DetailAsync();
            DeliverableView deliverable = Assert.Single(after.Review!.Deliverables);
            Assert.Equal(expected, deliverable.PullRequest!.State);
            Assert.Equal(WorkStatus.Approved, after.Status);
            Assert.Equal((ReviewOutcome.Approved, 1), (deliverable.Outcome, deliverable.Rounds.Count));
            Assert.Equal((entries, notices), ((await FeedAsync()).Count, (await ItemsAsync(_mona)).Count));
        }
    }

    [Fact]
    public async Task An_approval_dismissed_on_GitHub_stands_no_longer_stays_in_the_history_and_puts_the_open_Review_back_to_waiting()
    {
        await ConnectAsync();
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false }, Ct);
        FakePullRequest pull = GitHub.Pull(7);
        pull.Decision = "REVIEW_REQUIRED";
        await RequestAsync(Linked(pull));
        Assert.Equal(ReviewDecision.ReviewRequired, (await OnlyAsync()).PullRequest!.ReviewState);
        pull.Review("octocat", "APPROVED");
        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);
        DeliverableView approved = await OnlyAsync();
        Assert.Equal((ReviewDecision.Approved, "octocat"), (approved.PullRequest!.ReviewState, Assert.Single(approved.PullRequest.Reviews).Login));
        Assert.Equal((ReviewOutcome.Approved, false, HasanaServer.START), (approved.Outcome, approved.Rounds[0].IsApprovedByMerge, approved.Rounds[0].MirroredAt));

        pull.Dismiss("octocat");
        pull.Decision = "REVIEW_REQUIRED";
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
        await DeliverAsync("pull_request_review.submitted", pull);

        DeliverableView dismissed = await OnlyAsync();
        Assert.Empty(dismissed.PullRequest!.Reviews);
        Assert.Equal(ReviewDecision.ReviewRequired, dismissed.PullRequest.ReviewState);
        Assert.Equal((ReviewOutcome.Pending, true), (dismissed.Outcome, dismissed.IsPending));
        ReviewRoundView round = Assert.Single(dismissed.Rounds);
        Assert.Equal(("octocat", Verdict.Approve, null), (Assert.Single(round.GitHubReviews!).Login, round.GitHubReviews![0].Kind, round.MirroredAt));
        Assert.Equal(WorkStatus.InReview, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_round_approved_on_GitHub_keeps_what_decided_it_when_the_pull_request_is_merged_later()
    {
        await ConnectAsync();
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false }, Ct);
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull), Linked(GitHub.Pull(8)));
        pull.Review("octocat", "APPROVED");
        await DeliverAsync("pull_request_review.submitted", pull);
        DateTimeOffset? approvedAt = (await DetailAsync()).Review!.Deliverables[0].Rounds[0].MirroredAt;

        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(5));
        pull.State = "MERGED";
        await DeliverAsync("pull_request.closed", pull);
        GitHub.Pull(8).State = "MERGED";
        await DeliverAsync("pull_request.closed", GitHub.Pull(8));

        IReadOnlyList<DeliverableView> deliverables = (await DetailAsync()).Review!.Deliverables;
        Assert.All(deliverables, deliverable => Assert.Equal((PullRequestState.Merged, ReviewOutcome.Approved), (deliverable.PullRequest!.State, deliverable.Outcome)));
        Assert.Equal((approvedAt, false), (deliverables[0].Rounds[0].MirroredAt, deliverables[0].Rounds[0].IsApprovedByMerge));
        Assert.True(deliverables[1].Rounds[0].IsApprovedByMerge);
    }

    [Theory]
    [InlineData(null, "APPROVED")]
    [InlineData("APPROVED", "APPROVED")]
    [InlineData(null, "CHANGES_REQUESTED")]
    [InlineData("CHANGES_REQUESTED", "CHANGES_REQUESTED")]
    public async Task A_review_given_before_the_pull_request_was_linked_decides_the_round_at_the_time_GitHub_tells(string? decision, string review)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        pull.Decision = decision;
        pull.ReviewedAt = HasanaServer.START.AddDays(-3);
        pull.Review("octocat", review);

        await RequestAsync(Linked(pull));

        Assert.Equal(HasanaServer.START.AddDays(-3), (await OnlyAsync()).Rounds[0].MirroredAt);
    }

    [Theory]
    [InlineData("MERGED")]
    [InlineData("CLOSED")]
    public async Task A_merge_or_a_close_read_late_decides_the_round_at_the_time_GitHub_tells(string state)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.State = state;
        pull.ClosedAt = _workspace.Server.Clock.GetUtcNow().AddMinutes(1);
        DateTimeOffset closedAt = pull.ClosedAt;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));

        await PollAsync();

        Assert.Equal(closedAt, (await OnlyAsync()).Rounds[0].MirroredAt);
    }

    [Fact]
    public async Task An_approval_that_stands_from_an_earlier_round_shows_on_the_pull_request_and_not_on_the_new_round()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Review("hubot", "APPROVED");
        pull.Review("octocat", "CHANGES_REQUESTED");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal(ReviewDecision.ChangesRequested, (await OnlyAsync()).PullRequest!.ReviewState);

        await ResubmitAsync();

        DeliverableView again = await OnlyAsync();
        Assert.Equal(2, again.Rounds.Count);
        Assert.Empty(again.Rounds[^1].GitHubReviews!);
        Assert.Equal(["hubot", "octocat"], again.PullRequest!.Reviews.Select(review => review.Login).Order());
        Assert.Equal((ReviewOutcome.Pending, ReviewDecision.ChangesRequested), (again.Outcome, again.PullRequest.ReviewState));
    }

    [Fact]
    public async Task Where_GitHub_requires_no_review_one_approval_makes_the_pull_request_approved_while_the_Review_waits_for_more()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm form = Linked(pull);
        form.ApprovalsAsked = 2;
        await RequestAsync(form);
        Assert.Equal(ReviewDecision.ReviewRequired, (await OnlyAsync()).PullRequest!.ReviewState);

        pull.Review("octocat", "APPROVED");
        await DeliverAsync("pull_request_review.submitted", pull);

        DeliverableView waiting = await OnlyAsync();
        Assert.Equal((ReviewDecision.Approved, ReviewOutcome.Pending), (waiting.PullRequest!.ReviewState, waiting.Outcome));
    }

    [Fact]
    public async Task A_pull_request_reopened_while_its_task_was_closed_starts_a_round_once_a_changed_verdict_opens_the_task_again()
    {
        FakePullRequest pull = await CloseOptionalAsync();
        VerdictForm verdict = new() { TaskId = _task, DeliverableId = (await DetailAsync()).Review!.Deliverables[1].Id, Round = 1, Verdict = Verdict.Approve };
        await _sara.Reviews.GiveVerdictAsync(verdict, Ct);
        pull.State = "OPEN";
        await DeliverAsync("pull_request.closed", pull);
        DeliverableView closed = (await DetailAsync()).Review!.Deliverables[0];
        Assert.Equal((WorkStatus.Approved, PullRequestState.Open, ReviewOutcome.Rejected, 1), ((await DetailAsync()).Status, closed.PullRequest!.State, closed.Outcome, closed.Rounds.Count));

        verdict.Verdict = Verdict.RequestChanges;
        verdict.Comment = "Shorter.";
        verdict.IsChange = true;
        await _sara.Reviews.GiveVerdictAsync(verdict, Ct);

        await WaitForAsync(async () => (await DetailAsync()).Review!.Deliverables[0].Rounds.Count == 2, TimeSpan.FromSeconds(1));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task A_merge_while_the_task_was_closed_approves_its_round_later_when_GitHub_could_not_be_read_as_the_task_opened_again(bool isOpeningTheTask, bool isSentBack)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm optional = Linked(pull);
        optional.IsOptional = true;
        await RequestAsync(optional, new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] });
        if (isSentBack)
        {
            pull.Review("octocat", "CHANGES_REQUESTED");
            await DeliverAsync("pull_request_review.submitted", pull);
        }

        ReviewOutcome before = isSentBack ? ReviewOutcome.ChangesRequested : ReviewOutcome.Pending;
        VerdictForm verdict = new() { TaskId = _task, DeliverableId = (await DetailAsync()).Review!.Deliverables[1].Id, Round = 1, Verdict = Verdict.Approve };
        await _sara.Reviews.GiveVerdictAsync(verdict, Ct);
        pull.State = "MERGED";
        await DeliverAsync("pull_request.closed", pull);
        TaskDetail closed = await DetailAsync();
        Assert.Equal((WorkStatus.Approved, PullRequestState.Merged, before), (closed.Status, closed.Review!.Deliverables[0].PullRequest!.State, closed.Review.Deliverables[0].Outcome));

        verdict.Verdict = Verdict.RequestChanges;
        verdict.Comment = "Shorter.";
        verdict.IsChange = true;
        GitHub.Uninstalled["alnoor/site"] = true;
        await _sara.Reviews.GiveVerdictAsync(verdict, Ct);
        await WaitForAsync(async () => (await DetailAsync()).Review!.Deliverables[0].PullRequest!.IsUnreadable, TimeSpan.FromSeconds(1));
        GitHub.Uninstalled.Clear();
        if (isOpeningTheTask)
        {
            await WaitForAsync(async () => IsApproved(await DetailAsync()), TimeSpan.FromSeconds(1));
        }
        else
        {
            await AgeReadsAsync();
            await PollAsync();
            Assert.True(IsApproved(await DetailAsync()));
        }

        int queries = GitHub.Queries;
        await AgeReadsAsync();
        await PollAsync();
        Assert.Equal(queries, GitHub.Queries);

        static bool IsApproved(TaskDetail detail) => detail.Review!.Deliverables[0] is { Outcome: ReviewOutcome.Approved } deliverable && deliverable.Rounds[0].IsApprovedByMerge;
    }

    [Fact]
    public async Task A_read_that_changes_nothing_but_its_time_reaches_the_pages_that_show_the_task_and_is_no_change_of_the_Review()
    {
        await ConnectAsync();
        await RequestAsync(Linked(GitHub.Pull(7)));
        DateTimeOffset readAt = (await OnlyAsync()).PullRequest!.ReadAt;
        int entries = (await FeedAsync()).Count;
        int version = await ReviewVersionAsync();
        ChangeSignal onTask = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), onTask.SignalAsync);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));

        await onTask.HearAsync(PollAsync);

        Assert.True((await OnlyAsync()).PullRequest!.ReadAt >= readAt.AddMinutes(30));
        Assert.Equal((entries, version), ((await FeedAsync()).Count, await ReviewVersionAsync()));
    }

    [Theory]
    [InlineData("MERGED", PullRequestState.Merged)]
    [InlineData("CLOSED", PullRequestState.Closed)]
    public async Task Everyone_who_reads_the_task_sees_who_opened_the_pull_request_its_size_its_branches_and_when_it_ended(string state, PullRequestState shown)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        pull.OpenedAt = HasanaServer.START.AddDays(-2);
        await RequestAsync(Linked(pull));

        PullRequestView open = (await OnlyAsync(_sara)).PullRequest!;
        Assert.Equal(("mona-dev", HasanaServer.START.AddDays(-2), (DateTimeOffset?)null), (open.OpenedBy, open.OpenedAt, open.ClosedAt));
        Assert.Equal((new PullRequestSize(128, 34, 6), "feature/new-hero", "main"), (open.Size, open.SourceBranch, open.TargetBranch));

        pull.Additions = 130;
        pull.State = state;
        pull.ClosedAt = HasanaServer.START.AddMinutes(5);
        await DeliverAsync("pull_request.closed", pull);

        PullRequestView ended = (await OnlyAsync(_sara)).PullRequest!;
        Assert.Equal((shown, pull.ClosedAt, new PullRequestSize(130, 34, 6)), (ended.State, ended.ClosedAt!.Value, ended.Size));
    }

    [Fact]
    public async Task A_pull_request_whose_opener_deleted_their_account_names_nobody_and_overlong_names_are_cut()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        pull.OpenedBy = null;
        pull.SourceBranch = new string('b', PullRequest.MAX_BRANCH_LENGTH + 1);

        await RequestAsync(Linked(pull));

        PullRequestView read = (await OnlyAsync()).PullRequest!;
        Assert.Null(read.OpenedBy);
        Assert.Equal(PullRequest.MAX_BRANCH_LENGTH, read.SourceBranch.Length);
    }

    [Fact]
    public async Task A_merge_after_the_task_closed_reaches_the_pages_that_show_the_task()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);
        ChangeSignal onTask = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), onTask.SignalAsync);

        pull.State = "MERGED";
        await DeliverAsync("pull_request.closed", pull);

        await onTask.WaitAsync();
    }

    [Fact]
    public async Task Opening_a_closed_task_reads_its_open_pull_request_again()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        await _workspace.SetStatusDirectlyAsync(_task, WorkStatus.Done);
        pull.State = "MERGED";
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));

        await WaitForAsync(async () => (await OnlyAsync()).PullRequest!.State == PullRequestState.Merged, TimeSpan.FromSeconds(1));

        Assert.Equal((WorkStatus.Done, ReviewOutcome.Pending), ((await DetailAsync()).Status, (await OnlyAsync()).Outcome));
    }

    [Fact]
    public async Task When_GitHub_cannot_be_read_the_last_state_stays_and_reviewers_may_be_named_in_Hasana()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        DeliverableForm named = new() { Id = (await OnlyAsync()).Id, ReviewerIds = [_sara.Id] };
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubDecidesReview, () => ChangeAsync(named));

        GitHub.Uninstalled["alnoor/site"] = true;
        await DeliverAsync("pull_request.closed", pull);
        DeliverableView lost = await OnlyAsync();
        Assert.Equal((true, PullRequestState.Open, ReviewOutcome.Pending), (lost.PullRequest!.IsUnreadable, lost.PullRequest.State, lost.Outcome));

        await ChangeAsync(named);

        DeliverableView taken = await OnlyAsync();
        Assert.Equal([AskEnding.TakenBack], await GitHubAsksAsync());
        Assert.Equal((false, 2), (taken.PullRequest!.IsDeciding, taken.Rounds.Count));
        Assert.Equal(["Sara Nasser"], taken.WaitingOn.Select(person => person.Name));
    }

    [Fact]
    public async Task A_pull_request_is_not_asked_of_the_required_reviewers_who_still_answer_for_other_deliverables()
    {
        await ConnectAsync();
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_sara.Id] }, Ct);
        DeliverableForm link = Linked(GitHub.Pull(7));
        await RequestAsync(link, new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] });

        IReadOnlyList<DeliverableView> deliverables = (await DetailAsync()).Review!.Deliverables;

        Assert.Equal(["", "Copy"], deliverables.Select(deliverable => deliverable.Name));
        Assert.Empty(deliverables[0].Reviewers);
        Assert.Equal([_sara.Id], deliverables[1].Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Fact]
    public async Task A_pull_request_without_a_name_goes_by_its_kind_beside_others_and_keeps_its_round_as_they_come()
    {
        await ConnectAsync();
        await RequestAsync(Linked(GitHub.Pull(7)));
        DeliverableView alone = await OnlyAsync();

        await ChangeAsync(new DeliverableForm { Id = alone.Id, PullRequestUrl = alone.PullRequest!.Url }, new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] }, Linked(GitHub.Pull(8)));

        WorkReviewView review = (await DetailAsync()).Review!;
        Assert.Equal(["", "Copy", ""], review.Deliverables.Select(deliverable => deliverable.Name));
        Assert.Equal([(DeliverableCarries.PullRequest, null), (null, null), (DeliverableCarries.PullRequest, 2)],
            review.Deliverables.Select(deliverable => review.HeadingOf(deliverable.Id)).Select(heading => (heading.GoesBy.Carries, heading.Number)));
        ReviewRoundView round = Assert.Single(review.Deliverables[0].Rounds);
        Assert.Equal((alone.Rounds[0].Number, alone.Rounds[0].Revision), (round.Number, round.Revision));
        Assert.Equal(["alnoor/site#7", "alnoor/site#8"], review.Deliverables.Select(deliverable => deliverable.PullRequest?.Reference).OfType<string>());
    }

    [Fact]
    public async Task A_read_asked_later_wins_when_the_earlier_one_is_taken_over_first()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(1);
        await RequestAsync(Linked(pull));
        int queries = GitHub.Queries;
        TaskCompletionSource first = GitHub.Hold();
        TaskCompletionSource second = GitHub.Hold();

        Task earlier = DeliverAsync("pull_request.closed", pull);
        await WaitForAsync(() => Task.FromResult(GitHub.Queries > queries), TimeSpan.FromSeconds(1));
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        pull.State = "MERGED";
        Task later = DeliverAsync("pull_request.closed", pull);
        await WaitForAsync(() => Task.FromResult(GitHub.Queries > queries + 1), TimeSpan.FromSeconds(1));
        _workspace.Server.Clock.Advance(TimeSpan.FromSeconds(1));
        first.SetResult();
        await earlier;
        second.SetResult();
        await later;

        Assert.Equal(PullRequestState.Merged, (await OnlyAsync()).PullRequest!.State);
    }

    [Fact]
    public async Task Only_review_asked_again_after_a_round_was_sent_back_starts_the_next_one()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Review("octocat", "CHANGES_REQUESTED");
        pull.Review("hubot", "CHANGES_REQUESTED");
        pull.Decision = "CHANGES_REQUESTED";
        await DeliverAsync("pull_request_review.submitted", pull);
        pull.Requested.Add("octocat");
        pull.Requested.Add("hubot");
        await DeliverAsync("pull_request_review.submitted", pull);
        pull.Review("octocat", "CHANGES_REQUESTED");
        await DeliverAsync("pull_request_review.submitted", pull);

        await DeliverAsync("pull_request_review.submitted", pull);

        DeliverableView sentBack = await OnlyAsync();
        Assert.Equal((2, ReviewOutcome.ChangesRequested), (sentBack.Rounds.Count, sentBack.Outcome));

        pull.Requested.Add("octocat");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal((3, ReviewOutcome.Pending), ((await OnlyAsync()).Rounds.Count, (await OnlyAsync()).Outcome));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_reopening_nobody_delivered_is_found_by_reading_again(bool isOpeningTheTask)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.State = "CLOSED";
        await DeliverAsync("pull_request.closed", pull);

        pull.State = "OPEN";

        if (isOpeningTheTask)
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
            await WaitForAsync(async () => (await OnlyAsync()).Rounds.Count == 2, TimeSpan.FromSeconds(1));
        }
        else
        {
            _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));
            await PollAsync();
            Assert.Equal(WorkStatus.InReview, await OnlyRowStatusAsync());
        }
    }

    [Fact]
    public async Task A_delivery_is_read_even_when_its_sender_hangs_up()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Decision = "APPROVED";
        int queries = GitHub.Queries;
        TaskCompletionSource answer = GitHub.Hold();
        using CancellationTokenSource sender = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        Task<HttpResponseMessage> delivery = PostAsync(new Delivery("pull_request_review.submitted", pull, FakeGitHub.WEBHOOK_SECRET), sender.Token);
        await WaitForAsync(() => Task.FromResult(GitHub.Queries > queries), TimeSpan.Zero);
        await sender.CancelAsync();
        answer.SetResult();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => delivery);

        await WaitForAsync(async () => (await OnlyRowStatusAsync()) == WorkStatus.Approved, TimeSpan.Zero);
    }

    [Fact]
    public async Task Deliveries_waiting_for_GitHub_to_answer_keep_no_other_from_being_taken()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        int queries = GitHub.Queries;
        TaskCompletionSource[] answers = Enumerable.Range(0, GitHubEndpointExtensions.MAX_DELIVERIES).Select(_ => GitHub.Hold()).ToArray();

        Task[] waiting = answers.Select(_ => DeliverAsync("pull_request_review.submitted", pull)).ToArray();
        await WaitForAsync(() => Task.FromResult(GitHub.Queries == queries + waiting.Length), TimeSpan.Zero);
        await DeliverAsync("pull_request.closed", GitHub.Pull(8)).WaitAsync(TimeSpan.FromSeconds(20), Ct);

        foreach (TaskCompletionSource answer in answers)
            answer.SetResult();

        await Task.WhenAll(waiting);
    }

    [Theory]
    [InlineData("https://github.example.com")]
    [InlineData("https://github.com.example")]
    public async Task A_pull_request_of_another_server_than_the_connected_one_is_not_read_there(string server)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        await Settings(_workspace.Admin).SaveKeysAsync(Keys(server), Ct);
        pull.State = "MERGED";
        int queries = GitHub.Queries;

        await DeliverAsync("pull_request.closed", pull);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(2));
        await WaitForAsync(async () => (await OnlyAsync()).PullRequest!.IsUnreadable, TimeSpan.FromSeconds(1));

        DeliverableView kept = await OnlyAsync();
        Assert.Equal((PullRequestState.Open, ReviewOutcome.Pending), (kept.PullRequest!.State, kept.Outcome));
        Assert.Equal(queries, GitHub.Queries);
    }

    [Fact]
    public async Task Resubmitting_reads_nothing_from_another_server_than_the_pull_requests()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Review("octocat", "CHANGES_REQUESTED");
        await DeliverAsync("pull_request_review.submitted", pull);
        await Settings(_workspace.Admin).SaveKeysAsync(Keys("https://github.example.com"), Ct);
        pull.State = "MERGED";

        await ResubmitAsync();

        DeliverableView again = await OnlyAsync();
        Assert.Equal((2, true, PullRequestState.Open), (again.Rounds.Count, again.PullRequest!.IsUnreadable, again.PullRequest.State));
    }

    [Fact]
    public async Task A_pull_request_taken_over_in_Hasana_is_asked_of_no_required_reviewer()
    {
        await ConnectAsync();
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_sara.Id] }, Ct);
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        GitHub.Uninstalled["alnoor/site"] = true;
        await DeliverAsync("pull_request.closed", pull);

        await ChangeAsync(new DeliverableForm { Id = (await OnlyAsync()).Id, ReviewerIds = [_lead.Id] });

        DeliverableView taken = await OnlyAsync();
        Assert.Equal([_lead.Id], taken.Reviewers.Select(reviewer => reviewer.Person.Id));

        await _lead.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = taken.Id, Round = 2, Verdict = Verdict.RequestChanges, Comment = "Again." }, Ct);
        await ResubmitAsync();

        Assert.Equal([_lead.Id], (await OnlyAsync()).Reviewers.Select(reviewer => reviewer.Person.Id));
    }

    [Theory]
    [InlineData("pull_request.approved-without-rule", PullRequestState.Open, ReviewOutcome.Approved, "2026-12-16T19:47:04Z")]
    [InlineData("pull_request.changes-requested", PullRequestState.Open, ReviewOutcome.ChangesRequested, "2026-12-16T12:45:03Z")]
    [InlineData("pull_request.merged", PullRequestState.Merged, ReviewOutcome.Approved, "2026-12-16T17:12:31Z")]
    public async Task A_recorded_GraphQL_reply_is_read_as_GitHub_wrote_it(string reply, PullRequestState state, ReviewOutcome expected, string decidedAt)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        JsonNode recorded = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Payloads", $"{reply}.json"), Ct))!;
        pull.Recorded = recorded["data"]!["p0"]!["pullRequest"]!.AsObject();

        await RequestAsync(Linked(pull));

        DeliverableView read = await OnlyAsync();
        Assert.Equal((pull.Recorded["title"]!.GetValue<string>(), state, expected), (read.PullRequest!.Title, read.PullRequest.State, read.Outcome));
        Assert.NotEmpty(read.Rounds[^1].GitHubReviews!);
        Assert.Equal(DateTimeOffset.Parse(decidedAt, CultureInfo.InvariantCulture), read.Rounds[^1].MirroredAt);
    }

    [Fact]
    public async Task Null_reviews_and_review_requests_in_a_reply_are_passed_over_when_GitHub_decides()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        pull.Decision = "REVIEW_REQUIRED";
        pull.Review("octocat", "CHANGES_REQUESTED");
        pull.Requested.Add("hubot");
        JsonObject reply = pull.ToJson();
        reply["latestOpinionatedReviews"]!["nodes"]!.AsArray().Insert(0, null);
        reply["reviewRequests"]!["nodes"]!.AsArray().Insert(0, null);
        pull.Recorded = reply;

        await RequestAsync(Linked(pull));

        DeliverableView read = await OnlyAsync();
        Assert.Equal(ReviewOutcome.Pending, read.Outcome);
        Assert.Equal("octocat", Assert.Single(read.Rounds[^1].GitHubReviews!).Login);
        Assert.Equal(["hubot"], read.PullRequest!.RequestedNames);
    }

    [Fact]
    public async Task A_pull_request_whose_reply_cannot_be_read_stays_as_it_was_while_the_others_are_read_and_is_asked_no_sooner_than_they_are()
    {
        await ConnectAsync();
        FakePullRequest garbled = GitHub.Pull(7);
        FakePullRequest other = GitHub.Pull(8);
        await RequestAsync(Linked(garbled), Linked(other));
        garbled.State = "MERGED";
        garbled.Decision = "APPROVED";
        JsonObject reply = garbled.ToJson();
        reply["latestOpinionatedReviews"] = null;
        garbled.Recorded = reply;
        other.Title = "Draw the footer";
        await AgeReadsAsync();

        PullRequestPollWorker worker = ActivatorUtilities.CreateInstance<PullRequestPollWorker>(_workspace.Server.Services);
        await CheckAsync();

        await using HasanaDbContext after = _workspace.OpenDatabase();
        List<PullRequest> pulls = await after.PullRequests.AsNoTracking().OrderBy(pull => pull.Number).ToListAsync(Ct);
        Assert.Equal([("Draw the new hero", PullRequestState.Open, false), ("Draw the footer", PullRequestState.Open, false)], pulls.Select(pull => (pull.Title, pull.State, pull.IsUnreadable)));
        Assert.Equal(WorkStatus.InReview, await OnlyRowStatusAsync());
        Assert.True(_workspace.Server.Log.Has("pull request 7 in alnoor/site could not be read"));

        int queries = GitHub.Queries;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(15));
        await CheckAsync();
        Assert.Equal(queries, GitHub.Queries);

        garbled.Recorded = null;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(15));
        await CheckAsync();
        Assert.Equal(PullRequestState.Merged, await after.PullRequests.Where(pull => pull.Number == 7).Select(pull => pull.State).SingleAsync(Ct));

        Task CheckAsync() => _workspace.Server.RunAsync(() => worker.CheckOnceAsync(Ct));
    }

    [Fact]
    public async Task Pull_requests_GitHub_did_not_answer_about_while_it_was_down_are_asked_for_again_at_the_next_check()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));
        pull.Decision = "APPROVED";
        await AgeReadsAsync();
        PullRequestPollWorker worker = ActivatorUtilities.CreateInstance<PullRequestPollWorker>(_workspace.Server.Services);
        GitHub.IsDown = true;
        await _workspace.Server.RunAsync(() => worker.CheckOnceAsync(Ct));
        Assert.Equal(WorkStatus.InReview, await OnlyRowStatusAsync());

        GitHub.IsDown = false;
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(15));
        await _workspace.Server.RunAsync(() => worker.CheckOnceAsync(Ct));

        Assert.Equal(WorkStatus.Approved, await OnlyRowStatusAsync());
    }

    [Fact]
    public async Task Pull_requests_GitHub_left_unanswered_while_it_answered_others_are_asked_for_again_at_the_next_check()
    {
        await ConnectAsync();
        FakePullRequest answered = GitHub.Pull(7);
        FakePullRequest left = GitHub.Pull(8, "Shop");
        await RequestAsync(Linked(answered), Linked(left));
        (answered.Title, left.Title) = ("Draw the footer", "Draw the basket");
        await AgeReadsAsync();
        PullRequestPollWorker worker = ActivatorUtilities.CreateInstance<PullRequestPollWorker>(_workspace.Server.Services);
        GitHub.Barred["alnoor/shop"] = HttpStatusCode.BadGateway;
        await _workspace.Server.RunAsync(() => worker.CheckOnceAsync(Ct));
        Assert.Equal(["Draw the footer", "Draw the new hero"], await TitlesAsync());

        GitHub.Barred.Clear();
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(15));
        await _workspace.Server.RunAsync(() => worker.CheckOnceAsync(Ct));

        Assert.Equal(["Draw the footer", "Draw the basket"], await TitlesAsync());

        async Task<IEnumerable<string>> TitlesAsync() => (await DetailAsync()).Review!.Deliverables.Select(deliverable => deliverable.PullRequest!.Title);
    }

    [Theory]
    [InlineData("OPEN", "Draw the new hero", PullRequestState.Open, ReviewOutcome.Pending)]
    [InlineData("MERGED", "Draw the hero again", PullRequestState.Merged, ReviewOutcome.Approved)]
    public async Task A_pull_request_whose_review_decision_failed_stays_as_it_was_unless_its_state_decides_while_the_others_are_read(string state, string title, PullRequestState read, ReviewOutcome outcome)
    {
        await ConnectAsync();
        FakePullRequest failing = GitHub.Pull(7);
        FakePullRequest other = GitHub.Pull(8);
        await RequestAsync(Linked(failing), Linked(other));
        failing.Title = "Draw the hero again";
        failing.State = state;
        failing.Decision = "REVIEW_REQUIRED";
        failing.IsDecisionFailing = true;
        failing.Review("octocat", "APPROVED");
        other.Review("octocat", "APPROVED");

        await AgeReadsAsync();
        await PollAsync();

        IReadOnlyList<DeliverableView> deliverables = (await DetailAsync()).Review!.Deliverables;
        Assert.Equal((title, read, outcome), (deliverables[0].PullRequest!.Title, deliverables[0].PullRequest!.State, deliverables[0].Outcome));
        Assert.Equal(ReviewOutcome.Approved, deliverables[1].Outcome);
    }

    [Fact]
    public async Task Cancelling_the_review_ends_the_round_GitHub_decides()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));

        await _mona.Reviews.CancelRequestAsync(_task, Ct);
        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);

        DeliverableView ended = await OnlyAsync();
        Assert.Equal((true, ReviewOutcome.Pending), (ended.IsOver, ended.Outcome));
        Assert.Equal(ReviewDecision.Approved, ended.PullRequest!.ReviewState);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);

        pull.State = "MERGED";
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(30));
        await PollAsync();

        DeliverableView merged = await OnlyAsync();
        Assert.Equal((PullRequestState.Merged, true, ReviewOutcome.Pending), (merged.PullRequest!.State, merged.IsOver, merged.Outcome));
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task Where_approval_does_not_complete_an_approved_pull_request_returns_the_task_to_progress()
    {
        await ConnectAsync();
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldCompleteOnApproval = false }, Ct);
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(Linked(pull));

        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);

        Assert.Equal(ReviewOutcome.Approved, (await OnlyAsync()).Outcome);
        Assert.Equal(WorkStatus.InProgress, (await DetailAsync()).Status);
    }

    [Fact]
    public async Task A_type_that_starts_with_a_pull_request_keeps_only_what_applies_to_one()
    {
        await _lead.Teams.SaveReviewTypeAsync(CodeReview(approvals: null), Ct);
        ReviewTypeView single = await TypeAsync();
        ReviewTypeForm changed = CodeReview(approvals: 2);
        changed.Id = single.Id;
        await _lead.Teams.SaveReviewTypeAsync(changed, Ct);
        ReviewTypeView twice = await TypeAsync();

        Assert.Equal((_pullKind, ApprovalRule.AtLeast, 1), (single.DeliverableKindId, single.Rule, single.ApprovalsAsked));
        Assert.Equal((VerdictNames.Standard, DefaultReviewer.PersonBefore, 3, 2), (twice.Verdicts, twice.DefaultReviewer, twice.DueWorkingDays, twice.ApprovalsAsked));
        changed.Rule = ApprovalRule.All;
        changed.ApprovalsAsked = 5;
        await _lead.Teams.SaveReviewTypeAsync(changed, Ct);
        Assert.Equal((ApprovalRule.AtLeast, 5), ((await TypeAsync()).Rule, (await TypeAsync()).ApprovalsAsked));
        changed.ApprovalsAsked = 0;
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidApprovalCount, () => _lead.Teams.SaveReviewTypeAsync(changed, Ct));
        changed.Rule = ApprovalRule.AtLeast;
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidApprovalCount, () => _lead.Teams.SaveReviewTypeAsync(changed, Ct));

        await _lead.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = _art, Id = _pullKind, Carries = DeliverableCarries.PullRequest, IsOffered = false }, Ct);
        await _lead.Teams.SaveReviewTypeAsync(CodeReview(approvals: 4, id: single.Id), Ct);

        Assert.Equal(4, (await TypeAsync()).ApprovalsAsked);
        ReviewTypeForm other = CodeReview(approvals: 1);
        other.Name = "Another";
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownDeliverableKind, () => _lead.Teams.SaveReviewTypeAsync(other, Ct));
        TeamPolicies policies = await _lead.Teams.GetPoliciesAsync(_art, Ct);
        Assert.All(policies.Changes.Where(change => change.Policy == TeamPolicy.ReviewTypes), change => Assert.True(ReviewTypeRecord.From(change.To).IsLeftToGitHub));
    }

    [Fact]
    public async Task A_type_starts_with_a_pull_request_only_while_one_can_be_asked()
    {
        await _lead.Teams.SaveReviewTypeAsync(CodeReview(approvals: 2), Ct);
        Assert.Null((await OfferedAsync()).DeliverableKindId);

        await ConnectAsync();
        OfferedReviewType offered = await OfferedAsync();
        Assert.Equal((_pullKind, 2), (offered.DeliverableKindId, offered.ApprovalsAsked));

        await _lead.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = _art, Id = _pullKind, Carries = DeliverableCarries.PullRequest, IsOffered = false }, Ct);
        Assert.Null((await OfferedAsync()).DeliverableKindId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_request_with_a_type_links_the_pull_request_and_follows_GitHub(bool isJoining)
    {
        await ConnectAsync();
        await _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, RequiredReviewerIds = [_sara.Id] }, Ct);
        if (isJoining)
            await RequestAsync(new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] });

        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm asked = await TypedAsync(pull);
        await RequestAsync(asked);

        DeliverableView made = await TypedOnlyAsync();
        Assert.Equal(("Code review", 2, asked.DueDate, true), (made.Name, made.ApprovalsNeeded, made.DueDate, made.PullRequest!.IsDeciding));
        Assert.Empty(made.Reviewers);

        pull.Review("octocat", "APPROVED");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal(ReviewOutcome.Pending, (await TypedOnlyAsync()).Outcome);
        pull.Review("hubot", "APPROVED");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal(ReviewOutcome.Approved, (await TypedOnlyAsync()).Outcome);
    }

    [Fact]
    public async Task A_request_with_a_type_is_refused_for_a_pull_request_that_is_missing_or_not_named()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm asked = await TypedAsync(pull);
        asked.PullRequestUrl = "https://gitlab.com/alnoor/site/pull/7";
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidPullRequestAddress, () => RequestAsync(asked));

        asked.PullRequestUrl = pull.Url;
        asked.KindId = null;
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => RequestAsync(asked));
        Assert.Null((await DetailAsync()).Review);
    }

    [Fact]
    public async Task Asking_a_type_again_starts_the_next_round_of_its_pull_request()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(await TypedAsync(pull));
        await AskForChangesAsync(pull);
        DeliverableForm again = new() { TypeId = (await TypeAsync()).Id, PullRequestUrl = pull.Url, ApprovalsAsked = 3 };
        await TestWorkspace.AssertRefusedAsync(Refusal.GitHubDecidesReview,
            () => RequestAsync(new DeliverableForm { TypeId = again.TypeId, ReviewerIds = [_sara.Id] }));

        await RequestAsync(again);

        DeliverableView next = await OnlyAsync();
        Assert.Equal((2, ReviewOutcome.Pending, 3, true), (next.Rounds.Count, next.Outcome, next.ApprovalsNeeded, next.PullRequest!.IsDeciding));
    }

    [Fact]
    public async Task A_request_with_a_type_that_names_no_number_of_approvals_takes_the_types_and_again_the_pull_requests_own()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm asked = await TypedAsync(pull);
        asked.ApprovalsAsked = null;
        await RequestAsync(asked);
        Assert.Equal(2, (await OnlyAsync()).ApprovalsNeeded);

        await AskForChangesAsync(pull);
        await _lead.Teams.SaveReviewTypeAsync(CodeReview(approvals: 4, id: asked.TypeId), Ct);
        await RequestAsync(new DeliverableForm { TypeId = asked.TypeId, PullRequestUrl = pull.Url });

        DeliverableView next = await OnlyAsync();
        Assert.Equal((2, 2), (next.Rounds.Count, next.ApprovalsNeeded));
    }

    [Fact]
    public async Task Asking_a_type_again_is_refused_for_another_pull_request()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm asked = await TypedAsync(pull);
        await RequestAsync(asked);
        await AskForChangesAsync(pull);

        DeliverableForm again = new() { TypeId = asked.TypeId, PullRequestUrl = GitHub.Pull(8).Url };
        await TestWorkspace.AssertRefusedAsync(Refusal.DeliverableKindCarriesOther, () => RequestAsync(again));
        Assert.Single((await OnlyAsync()).Rounds);

        again.PullRequestUrl = $"{pull.Url}/files";
        await RequestAsync(again);
        Assert.Equal(2, (await OnlyAsync()).Rounds.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reviewers_named_in_place_of_GitHub_on_a_typed_pull_request_answer_with_the_standard_verdicts(bool isAskedAgain)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        await RequestAsync(await TypedAsync(pull));
        if (isAskedAgain)
            await AskForChangesAsync(pull);

        GitHub.Uninstalled["alnoor/site"] = true;
        await DeliverAsync("pull_request.closed", pull);
        DeliverableView lost = await OnlyAsync();
        Assert.True(lost.PullRequest!.IsUnreadable);

        await (isAskedAgain
            ? RequestAsync(new DeliverableForm { TypeId = lost.TypeId, ReviewerIds = [_sara.Id] })
            : ChangeAsync(new DeliverableForm { Id = lost.Id, TypeId = lost.TypeId, ReviewerIds = [_sara.Id] }));

        DeliverableView taken = await OnlyAsync();
        Assert.Equal((false, 2, "Code review", VerdictNames.Standard), (taken.PullRequest!.IsDeciding, taken.Rounds.Count, taken.Name, taken.Verdicts));
        await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = taken.Id, Round = 2, Verdict = Verdict.Approve }, Ct);
        Assert.Equal(ReviewOutcome.Approved, (await OnlyAsync()).Outcome);
    }

    /// <summary>A Code review type that starts with a pull request, with answers that do not apply to one, asking <paramref name="approvals" />.</summary>
    private ReviewTypeForm CodeReview(int? approvals, long? id = null) => new()
    {
        TeamId = _art,
        Id = id,
        Name = "Code review",
        ApproveName = "Ship it",
        IsRejectHidden = true,
        DefaultReviewer = DefaultReviewer.Team,
        DueWorkingDays = 3,
        Rule = approvals is null ? ApprovalRule.All : ApprovalRule.AtLeast,
        ApprovalsAsked = approvals,
        DeliverableKindId = _pullKind,
    };

    private async Task<McpClient> OpenAgentAsync() => await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(_mona.Browser)).AccessToken);

    private object Approval(params object[] items) => new { request = new { taskId = _task, items } };

    /// <summary>Lists a page whose pull request 7 GitHub sent back, a second page and a poster, and gives the request for the approval of all three, with pull request 8 and a file.</summary>
    private async Task<object> MixedApprovalAsync()
    {
        long sentBack = await SentBackAsync(GitHub.Pull(7));
        long added = await ExpectAsync("Second page", _pullKind);
        long poster = await ExpectAsync("Poster", await FileKindAsync());
        return Approval(new { expectedId = sentBack }, new { expectedId = added, pullRequestUrl = GitHub.Pull(8).Url }, new { expectedId = poster, files = POSTER });
    }

    private async Task<long> FileKindAsync()
    {
        await _lead.Teams.SaveDeliverableKindAsync(new DeliverableKindForm { TeamId = _art, Name = "Print file", Carries = DeliverableCarries.File }, Ct);
        return (await _lead.Teams.GetPoliciesAsync(_art, Ct)).DeliverableKinds.Single(kind => kind.Name == "Print file").Id;
    }

    /// <summary>Lists an Expected deliverable on the task that Sara is to approve, unless GitHub does.</summary>
    private async Task<long> ExpectAsync(string name, long? kindId = null)
    {
        ExpectedApprover? approver = kindId is null || kindId == _pullKind ? null : ExpectedApprover.Person(_sara.Id);
        await _workspace.Server.Api<IExpectedDeliverableService>(_lead.Browser).SaveAsync(new ExpectedDeliverableForm { TaskId = _task, Name = name, KindId = kindId, Approver = approver }, Ct);
        return (await DetailAsync()).Expected.Items[^1].Id;
    }

    /// <summary>Connects GitHub and lists an expected Pull request that GitHub sent <paramref name="pull" /> back for.</summary>
    private async Task<long> SentBackAsync(FakePullRequest pull)
    {
        await ConnectAsync();
        long item = await ExpectAsync("First page", _pullKind);
        await RequestAsync(new DeliverableForm { ExpectedId = item, PullRequestUrl = pull.Url });
        pull.Decision = "CHANGES_REQUESTED";
        await AskForChangesAsync(pull);
        Assert.Equal([ExpectedState.SentBack], await StatesAsync());
        return item;
    }

    private async Task<IReadOnlyList<ExpectedState>> StatesAsync() => (await DetailAsync()).Expected.Items.Select(item => item.State).ToList();

    /// <summary>Makes each of <paramref name="changes" /> while GitHub keeps back another answer to what <paramref name="ask" /> starts.</summary>
    private async Task WhileGitHubAnswersAsync(Func<Task> ask, params Func<Task>[] changes)
    {
        int asked = GitHub.Queries;
        List<TaskCompletionSource> answers = changes.Select(_ => GitHub.Hold()).ToList();
        try
        {
            Task asking = ask();
            foreach ((Func<Task> change, TaskCompletionSource answer) in changes.Zip(answers))
            {
                asked++;
                await CodeWaits.UntilAsync(() => Task.FromResult(GitHub.Queries >= asked || asking.IsCompleted));
                Assert.False(asking.IsCompleted);
                await change().WaitAsync(TimeSpan.FromSeconds(10), Ct);
                answer.SetResult();
            }
        }
        finally
        {
            foreach (TaskCompletionSource answer in answers)
                answer.TrySetResult();
        }
    }

    /// <summary>Checks that nobody was asked anything since the first round and that no file was stored.</summary>
    private async Task AssertNothingSentAsync()
    {
        Assert.Single((await OnlyAsync()).Rounds);
        Assert.Equal(ExpectedState.SentBack, (await StatesAsync())[0]);
        Assert.Empty(_workspace.Server.Files.Keys);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.Attachments.IgnoreQueryFilters().AnyAsync(Ct));
    }

    /// <summary>Has GitHub send <paramref name="pull" /> back.</summary>
    private async Task AskForChangesAsync(FakePullRequest pull)
    {
        pull.Review("octocat", "CHANGES_REQUESTED");
        await DeliverAsync("pull_request_review.submitted", pull);
        Assert.Equal(ReviewOutcome.ChangesRequested, (await OnlyAsync()).Outcome);
    }

    private async Task<ReviewTypeView> TypeAsync() => Assert.Single((await _lead.Teams.GetPoliciesAsync(_art, Ct)).ReviewTypes);

    private async Task<OfferedReviewType> OfferedAsync() => Assert.Single((await _mona.Reviews.GetRequestOptionsAsync(_task, Ct)).Types);

    /// <summary>Makes the Code review type and gives the form that asks with its defaults for <paramref name="pull" />.</summary>
    private async Task<DeliverableForm> TypedAsync(FakePullRequest pull)
    {
        await _lead.Teams.SaveReviewTypeAsync(CodeReview(approvals: 2), Ct);
        OfferedReviewType offered = await OfferedAsync();
        return new DeliverableForm { TypeId = offered.Id, KindId = offered.DeliverableKindId, DueDate = offered.DueDate, ApprovalsAsked = offered.ApprovalsAsked, PullRequestUrl = pull.Url };
    }

    private async Task<DeliverableView> TypedOnlyAsync() => Assert.Single((await DetailAsync()).Review!.Deliverables, deliverable => deliverable.TypeId is not null);

    private IGitHubService Settings(TestWorkspace.Member member) => _workspace.Server.Api<IGitHubService>(member.Browser);

    internal static GitHubKeysForm Keys(string server = "") => new() { ServerAddress = server, AppId = (int)FakeGitHub.APP_ID, PrivateKey = FakeGitHub.PrivateKey, WebhookSecret = FakeGitHub.WEBHOOK_SECRET };

    private DeliverableKindForm KindForm(DeliverableKindView kind, bool isOffered) =>
        new() { TeamId = _art, Id = kind.Id, Name = kind.Name, Carries = kind.Carries, Icon = kind.Icon, IsOffered = isOffered };

    private DeliverableForm Linked(FakePullRequest pull) => new() { PullRequestUrl = pull.Url, KindId = _pullKind };

    /// <summary>How each ask of GitHub ended, the oldest first; null for one still waiting.</summary>
    private async Task<List<AskEnding?>> GitHubAsksAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.RoundAsks.Where(ask => ask.PersonId == null && ask.TeamId == null).OrderBy(ask => ask.Id).Select(ask => ask.Ending).ToListAsync(Ct);
    }

    private Task<GitHubSettings> ConnectAsync() => Settings(_workspace.Admin).SaveKeysAsync(Keys(), Ct);

    private Task RequestAsync(params DeliverableForm[] deliverables) =>
        _mona.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);

    private Task ChangeAsync(params DeliverableForm[] deliverables) =>
        _mona.Reviews.ChangeRequestAsync(new RequestApprovalForm { TaskId = _task, Deliverables = deliverables.ToList() }, Ct);

    private async Task ResubmitAsync() =>
        await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = (await OnlyAsync()).Id }, Ct);

    private Task RequireMergeAsync() => _lead.Projects.SetReviewRulesAsync(new ReviewRulesForm { ProjectId = _project, ShouldRequireMerge = true }, Ct);

    private Task<TaskDetail> DetailAsync() => _mona.Tasks.GetTaskAsync(_task, Ct);

    private Task<DeliverableView> OnlyAsync() => OnlyAsync(_mona);

    private async Task<DeliverableView> OnlyAsync(TestWorkspace.Member reader) => Assert.Single((await reader.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables);

    /// <summary>The task's status from its project's list, which unlike opening the task reads nothing from GitHub.</summary>
    private async Task<WorkStatus> OnlyRowStatusAsync() =>
        (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).Sections.SelectMany(section => section.Tasks).Single(row => row.Id == _task).Status;

    private Task<IReadOnlyList<ActivityView>> FeedAsync() => _workspace.Server.Api<ITaskActivityService>(_mona.Browser).GetActivityAsync(_task, Ct);

    private Task<IReadOnlyList<InboxItemView>> ItemsAsync(TestWorkspace.Member member) => _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.WaitingOnOthers, Ct);

    private async Task DeliverAsync(string payload, FakePullRequest pull) =>
        (await PostAsync(new Delivery(payload, pull, FakeGitHub.WEBHOOK_SECRET))).EnsureSuccessStatusCode();

    /// <summary>Posts the recorded payload of <paramref name="delivery" />, pointed at its pull request and signed with its secret.</summary>
    private async Task<HttpResponseMessage> PostAsync(Delivery delivery, CancellationToken? sender = null)
    {
        (string payload, FakePullRequest pull, string secret) = delivery;
        JsonNode body = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Payloads", $"{payload}.json"), Ct))!;
        body["repository"]!["owner"]!["login"] = "Alnoor";
        body["repository"]!["name"] = "Site";
        body["pull_request"]!["number"] = pull.Number;
        byte[] bytes = Encoding.UTF8.GetBytes(body.ToJsonString());

        using HttpClient client = _workspace.Server.CreateOutsideClient();
        using ByteArrayContent content = new(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
        using HttpRequestMessage request = new(HttpMethod.Post, GitHubRoutes.WEBHOOKS);
        request.Content = content;
        request.Headers.Add("X-GitHub-Event", payload.Split('.')[0]);
        request.Headers.Add("X-Hub-Signature-256", FakeGitHub.Sign(bytes, secret));
        return await client.SendAsync(request, sender ?? Ct);
    }

    /// <summary>Has Mona hand the task off from Art to Design, which Lina leads too, and Lina take it there.</summary>
    private async Task HandOffToDesignAsync()
    {
        long design = await _workspace.CreateTeamAsync("Design");
        await _workspace.Admin.Teams.SetMemberAsync(new MembershipForm { TeamId = design, PersonId = _lead.Id, Role = TeamRole.Lead }, Ct);
        await _workspace.TurnOnPullRequestKindAsync(design);
        await _mona.HandOffAsync(_task, design);
        await _lead.AcceptAsync(_task, _lead.Id);
    }

    /// <summary>Has <paramref name="author" /> ask for review of a pull request, and of another deliverable that Sara approves first when asked too, that GitHub then approves.</summary>
    private async Task ApproveOnGitHubAsync(TestWorkspace.Member author, bool shouldAskSaraToo = false)
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        List<DeliverableForm> asked = [Linked(pull)];
        if (shouldAskSaraToo)
            asked.Add(new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] });

        await author.Reviews.RequestApprovalAsync(new RequestApprovalForm { TaskId = _task, Deliverables = asked }, Ct);
        if (shouldAskSaraToo)
            await _sara.Reviews.GiveVerdictAsync(new VerdictForm { TaskId = _task, DeliverableId = (await author.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables[1].Id, Round = 1, Verdict = Verdict.Approve }, Ct);

        pull.Decision = "APPROVED";
        await DeliverAsync("pull_request_review.submitted", pull);
    }

    /// <summary>Has Mona ask for review of an optional pull request, which GitHub then closes unmerged, and of Copy by Sara.</summary>
    private async Task<FakePullRequest> CloseOptionalAsync()
    {
        await ConnectAsync();
        FakePullRequest pull = GitHub.Pull(7);
        DeliverableForm optional = Linked(pull);
        optional.IsOptional = true;
        await RequestAsync(optional, new DeliverableForm { Name = "Copy", ReviewerIds = [_sara.Id] });
        pull.State = "CLOSED";
        await DeliverAsync("pull_request.closed", pull);
        return pull;
    }

    private async Task AssertToldByGitHubAsync(TestWorkspace.Member member, (NoticeKind Kind, long TaskId) expected)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Single(await db.InboxItems.Where(item => item.RecipientId == member.Id && item.Kind == expected.Kind && item.TaskId == expected.TaskId && item.ActorKind == ActorKind.GitHub).ToListAsync(Ct));
    }

    private async Task<int> ReviewVersionAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.WorkReviews.Where(review => review.TaskId == _task).Select(review => review.Version).SingleAsync(Ct);
    }

    /// <summary>Makes every read of a pull request half an hour older.</summary>
    private async Task AgeReadsAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.PullRequests.ExecuteUpdateAsync(update => update.SetProperty(pull => pull.ReadAt, pull => pull.ReadAt.AddMinutes(-30)), Ct);
    }

    private Task PollAsync() => _workspace.Server.RunCheckAsync<PullRequestPollWorker>();

    /// <summary>Lets the workers run, the clock moving <paramref name="step" /> at a time, until <paramref name="isDone" />.</summary>
    private async Task WaitForAsync(Func<Task<bool>> isDone, TimeSpan? step = null)
    {
        Stopwatch elapsed = Stopwatch.StartNew();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(20))
        {
            if (await isDone())
                return;

            _workspace.Server.Clock.Advance(step ?? TimeSpan.FromMinutes(1));
            await Task.Delay(TimeSpan.FromMilliseconds(100), TimeProvider.System, Ct);
        }

        Assert.Fail("GitHub was not read again.");
    }

    private readonly record struct Delivery(string Payload, FakePullRequest Pull, string Secret);
}
