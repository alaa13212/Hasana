using Hasana.Application.GitHub;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Apis.Tests;

/// <summary>When Hasana has GitHub read a pull request for a person, how often, and what it says of one it cannot read.</summary>
public sealed class PullRequestLinkTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private long _pullKind;
    private long _project;
    private long _task;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace _workspace = null!;

    private FakeGitHub GitHub => _workspace.Server.GitHub;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (art, TeamRole.Member));
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", art);
        _task = await _mona.QuickAddOwnAsync(_project, "Build the hero");
        await _workspace.TurnOnPullRequestKindAsync(art);
        _pullKind = await _workspace.KindIdAsync(art, DeliverableCarries.PullRequest);
        await ConnectAsync();
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task GitHub_is_not_asked_for_a_team_that_does_not_use_pull_requests()
    {
        await OfferPullRequestsAsync(false);

        await AssertRefusedUnaskedAsync(Refusal.UnknownDeliverableKind, () => RequestAsync(_task, Linked(7)));
        await RequestAsync(_task, Plain("Copy"));
        await AssertRefusedUnaskedAsync(Refusal.UnknownDeliverableKind, async () => await ChangeAsync(await StandingAsync(), Linked(7)));
    }

    [Fact]
    public async Task GitHub_is_not_asked_for_a_request_that_anything_else_refuses()
    {
        GitHub.Pull(7);
        await AssertRefusedUnaskedAsync(Refusal.DuplicateDeliverableName, () => RequestAsync(_task, Linked(7), Plain("Copy"), Plain("copy")));
        await AssertRefusedUnaskedAsync(Refusal.AuthorCannotReview, () => RequestAsync(_task, Linked(7), new DeliverableForm { Name = "Copy", ReviewerIds = [_mona.Id] }));
        await AssertRefusedUnaskedAsync(Refusal.InvalidPullRequestAddress, () => RequestAsync(_task, Linked(7), new DeliverableForm { Name = "Other", PullRequestUrl = "https://github.com/alnoor", KindId = _pullKind }));
        await RequestAsync(_task, Plain("Copy"));

        await AssertRefusedUnaskedAsync(Refusal.ReviewAlreadyRequested, () => RequestAsync(_task, Linked(7)));
        await AssertRefusedUnaskedAsync(Refusal.UnknownDeliverable, () => ChangeAsync(new DeliverableForm { Id = long.MaxValue, Name = "Copy", ReviewerIds = [_sara.Id] }, Linked(7)));
        await AssertRefusedUnaskedAsync(Refusal.DuplicateDeliverableName, async () => await ChangeAsync(await StandingAsync(), Linked(7), Plain("Copy")));
        await _workspace.SetStatusDirectlyAsync(_task, Domain.Tasks.WorkStatus.Done);
        await AssertRefusedUnaskedAsync(Refusal.ClosedTaskNotReviewed, async () => await ChangeAsync(await StandingAsync(), Linked(7)));
    }

    [Fact]
    public async Task One_pull_request_is_not_asked_twice_in_a_review_without_a_name()
    {
        GitHub.Pull(7);
        await AssertRefusedUnaskedAsync(Refusal.DuplicateDeliverableName, () => RequestAsync(_task, Linked(7), Linked(7)));
        await RequestAsync(_task, Linked(7), Linked(8));

        DeliverableForm[] standing = await StandingFormsAsync();
        await AssertRefusedUnaskedAsync(Refusal.DuplicateDeliverableName, () => ChangeAsync([.. standing, Linked(7)]));
        await ChangeAsync([.. standing, Linked(9)]);
        Assert.Equal(3, (await StandingFormsAsync()).Length);
    }

    [Fact]
    public async Task GitHub_is_not_asked_for_a_round_that_cannot_start()
    {
        GitHub.Pull(7);
        await RequestAsync(_task, Linked(7));

        await AssertRefusedUnaskedAsync(Refusal.ReviewStillPending, ResubmitAsync);
    }

    [Fact]
    public async Task One_request_links_a_limited_number_of_new_pull_requests()
    {
        DeliverableForm[] tooMany = Enumerable.Range(1, RequestApprovalForm.MAX_NEW_PULL_REQUESTS + 1).Select(Linked).ToArray();
        await AssertRefusedUnaskedAsync(Refusal.TooManyPullRequestsAsked, () => RequestAsync(_task, tooMany));

        await RequestAsync(_task, tooMany[1..]);

        DeliverableForm[] standing = await StandingFormsAsync();
        Assert.Equal((RequestApprovalForm.MAX_NEW_PULL_REQUESTS, 1), (standing.Length, GitHub.Queries));
        await AssertRefusedUnaskedAsync(Refusal.TooManyPullRequestsAsked,
            () => ChangeAsync([.. standing, .. Enumerable.Range(20, RequestApprovalForm.MAX_NEW_PULL_REQUESTS + 1).Select(Linked)]));
        await ChangeAsync([.. standing, Linked(20)]);
        Assert.Equal(standing.Length + 1, (await StandingFormsAsync()).Length);
    }

    [Fact]
    public async Task A_person_who_had_many_pull_requests_read_waits_ten_minutes_for_more()
    {
        GitHub.Pull(1).Decision = "CHANGES_REQUESTED";
        await RequestAsync(_task, Linked(1));
        foreach (int start in new[] { 2, 12, 22 })
            await RequestAsync(await _mona.QuickAddOwnAsync(_project, $"Part {start}"), Enumerable.Range(start, start == 22 ? 9 : 10).Select(Linked).ToArray());

        long another = await _mona.QuickAddOwnAsync(_project, "One more");
        await AssertRefusedUnaskedAsync(Refusal.TooManyPullRequestReads, () => RequestAsync(another, Linked(40)));
        await AssertRefusedUnaskedAsync(Refusal.TooManyPullRequestReads, ResubmitAsync);
        await _sara.Reviews.RequestApprovalAsync(FormOf(await _sara.QuickAddOwnAsync(_project, "Sara's"), Linked(41)), Ct);

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(10));
        await RequestAsync(another, Linked(40));
        await ResubmitAsync();
    }

    [Fact]
    public async Task Requests_to_two_servers_at_once_share_one_limit()
    {
        HasanaSession second = _workspace.AddServer();
        second.GitHub.Pull(7);
        GitHub.Pull(7);
        long[] ids = [_task, await _mona.QuickAddOwnAsync(_project, "Light the hero")];
        await using HasanaDbContext db = _workspace.OpenDatabase();
        DateTimeOffset now = _workspace.Server.Clock.GetUtcNow();
        await db.People.Where(person => person.Id == _mona.Id)
            .ExecuteUpdateAsync(update => update.SetProperty(person => person.PullRequestReads, 29).SetProperty(person => person.PullRequestReadsSince, now), Ct);

        IReviewService reviewsOnSecond = second.Api<IReviewService>(_mona.Browser);
        Refusal?[] outcomes = await Task.WhenAll(
            TestWorkspace.OutcomeAsync(() => RequestAsync(ids[0], Linked(7))),
            TestWorkspace.OutcomeAsync(() => reviewsOnSecond.RequestApprovalAsync(FormOf(ids[1], Linked(7)), Ct)));

        Assert.Equal([null, Refusal.TooManyPullRequestReads], outcomes.Order());
    }

    [Fact]
    public async Task Changing_a_request_again_and_again_has_GitHub_read_once_a_minute()
    {
        GitHub.Pull(7);
        await RequestAsync(_task, Linked(7));
        DateTimeOffset now = _workspace.Server.Clock.GetUtcNow();
        for (int approvals = 1; approvals <= 4; approvals++)
        {
            DeliverableForm standing = await StandingAsync();
            standing.ApprovalsAsked = approvals;
            await ChangeAsync(standing);
        }

        Assert.Equal([now, now.AddMinutes(1)], await RefreshesAsync());

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1.5));
        await ChangeAsync(await StandingAsync());
        Assert.Equal([now, now.AddMinutes(1), now.AddMinutes(2)], await RefreshesAsync());
    }

    private static DeliverableForm FormOf(DeliverableView deliverable) => new()
    {
        Id = deliverable.Id,
        Name = deliverable.Name,
        ReviewerIds = deliverable.Reviewers.Select(reviewer => reviewer.Person.Id).ToList(),
        ApprovalsAsked = deliverable.ApprovalsAsked,
        Rule = deliverable.Rule,
        PullRequestUrl = deliverable.PullRequest?.Url ?? string.Empty,
    };

    private static RequestApprovalForm FormOf(long taskId, params DeliverableForm[] deliverables) => new() { TaskId = taskId, Deliverables = deliverables.ToList() };

    /// <summary>A pull request GitHub has, asked as a deliverable.</summary>
    private DeliverableForm Linked(int number) => new() { PullRequestUrl = GitHub.Pull(number).Url, KindId = _pullKind };

    private DeliverableForm Plain(string name) => new() { Name = name, ReviewerIds = [_sara.Id] };

    private Task ConnectAsync(string server = "") => _workspace.Server.Api<IGitHubService>(_workspace.Admin.Browser).SaveKeysAsync(GitHubTests.Keys(server), Ct);

    private Task RequestAsync(long taskId, params DeliverableForm[] deliverables) => _mona.Reviews.RequestApprovalAsync(FormOf(taskId, deliverables), Ct);

    private Task ChangeAsync(params DeliverableForm[] deliverables) => _mona.Reviews.ChangeRequestAsync(FormOf(_task, deliverables), Ct);

    private async Task ResubmitAsync() => await _mona.Reviews.ResubmitAsync(new ResubmitForm { TaskId = _task, DeliverableId = (await StandingAsync()).Id!.Value }, Ct);

    private async Task<DeliverableForm> StandingAsync() => Assert.Single(await StandingFormsAsync());

    /// <summary>The deliverables of the task's review as a change of it sends them back.</summary>
    private async Task<DeliverableForm[]> StandingFormsAsync() => (await _mona.Tasks.GetTaskAsync(_task, Ct)).Review!.Deliverables.Select(FormOf).ToArray();

    private async Task OfferPullRequestsAsync(bool isOffered)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.DeliverableKinds.Where(kind => kind.Id == _pullKind).ExecuteUpdateAsync(update => update.SetProperty(kind => kind.IsOffered, isOffered), Ct);
    }

    /// <summary>When the queued reads of the task's pull requests are due.</summary>
    private async Task<List<DateTimeOffset>> RefreshesAsync()
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        return await db.Jobs.Where(job => job.Type.Contains("PullRequestRefresh")).OrderBy(job => job.RunAt).Select(job => job.RunAt).ToListAsync(Ct);
    }

    private async Task AssertRefusedUnaskedAsync(Refusal expected, Func<Task> call)
    {
        int calls = GitHub.Calls;
        await TestWorkspace.AssertRefusedAsync(expected, call);
        Assert.Equal(calls, GitHub.Calls);
    }
}
