using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class ProjectDecisionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", (_art, ItemVisibility.Public));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_picked_option_a_written_answer_and_a_declined_proposal_are_listed_newest_first()
    {
        await DecideAsync(new Decided(_task, "Which style?", DecisionOutcome.OptionPicked, "It ships sooner."));
        await DecideAsync(new Decided(_task, "What name?", DecisionOutcome.Answered, "Falcon"));
        await DecideAsync(new Decided(_task, "Add a mascot?", DecisionOutcome.Declined, "No budget."));

        ProjectDecisions listed = await ListAsync(_mona);

        Assert.Equal(
            [("Add a mascot?", DecisionOutcome.Declined, "", "<p dir=\"ltr\">No budget.</p>"), ("What name?", DecisionOutcome.Answered, "", "<p dir=\"ltr\">Falcon</p>"), ("Which style?", DecisionOutcome.OptionPicked, "Flat", "<p dir=\"ltr\">It ships sooner.</p>")],
            AskedOf(listed).Select(item => (item.Question, item.Result.Outcome, item.Result.Picked, item.Result.Words.Trim())));
        Assert.All(AskedOf(listed), item => Assert.Equal((_task, "Sketch the hero", "Sara Nasser"), (item.TaskId, item.TaskName, item.Decider.Name)));
        Assert.Equal(["Sara Nasser"], listed.Deciders.Select(person => person.Name));
        Assert.False(listed.HasMore);
    }

    [Fact]
    public async Task A_request_waiting_sent_back_or_withdrawn_is_not_listed()
    {
        await AskAsync((_task, "Waiting?"));
        await DecideAsync(new Decided(_task, "Revise?", DecisionOutcome.RevisionAsked, "Try again."));
        long withdrawn = await AskAsync((_task, "Withdrawn?"));
        await _mona.DecisionRequests.WithdrawAsync(new WithdrawDecisionRequestForm { TaskId = _task, DecisionRequestId = withdrawn }, Ct);

        Assert.Empty(AskedOf(await ListAsync(_mona)));
    }

    [Fact]
    public async Task Subtasks_at_any_depth_and_tasks_of_another_home_are_listed_until_they_leave_or_are_deleted()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick colours" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Check contrast" }, Ct);
        await DecideAsync(new Decided(grandchild, "How dark?", DecisionOutcome.Answered, "Very."));
        Assert.Equal("Check contrast", Assert.Single(AskedOf(await ListAsync(_mona))).TaskName);
        Assert.Empty(AskedOf(await ListAsync(_mona, new() { ProjectId = other })));

        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = other }, Ct);
        Assert.Single(AskedOf(await ListAsync(_mona, new() { ProjectId = other })));

        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = other }, Ct);
        Assert.Empty(AskedOf(await ListAsync(_mona, new() { ProjectId = other })));

        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(_task, Ct);
        Assert.Empty(AskedOf(await ListAsync(_mona)));
    }

    [Fact]
    public async Task A_reader_sees_only_Decisions_on_tasks_they_may_read()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Plan the launch");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Member));
        await DecideAsync(new Decided(hidden, "When?", DecisionOutcome.Answered, "May.", lina));
        long shared = await _mona.QuickAddAsync(secret, "Name the game");
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = shared, ProjectId = _project }, Ct);
        await DecideAsync(new Decided(shared, "What name?", DecisionOutcome.Answered, "Falcon"));

        ProjectDecisions listed = await ListAsync(_omar);
        Assert.Equal(["What name?"], AskedOf(listed).Select(item => item.Question));
        Assert.Equal(["Sara Nasser"], listed.Deciders.Select(person => person.Name));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Service(_omar).GetAsync(new ProjectDecisionsQuery { ProjectId = secret }, Ct));
        Assert.DoesNotContain(await OverviewAsync(_omar, _project), item => item.Question == "When?");
    }

    [Fact]
    public async Task The_filters_narrow_by_what_and_why_by_decider_and_by_source()
    {
        long second = await _mona.QuickAddAsync(_project, "Compose the theme");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Member));
        await DecideAsync(new Decided(_task, "Which style?", DecisionOutcome.OptionPicked, "It ships sooner."));
        await DecideAsync(new Decided(second, "Which instrument?", DecisionOutcome.Answered, "Strings", lina));

        Assert.Equal(["Which style?"], await QuestionsAsync(new() { Text = "flat" }));
        Assert.Equal(["Which style?"], await QuestionsAsync(new() { Text = "style sooner" }));
        Assert.Equal(["Which instrument?"], await QuestionsAsync(new() { Text = "strings" }));
        Assert.Empty(await QuestionsAsync(new() { Text = "painted" }));
        Assert.Equal(["Which instrument?"], await QuestionsAsync(new() { DeciderIds = [lina.Id] }));
        Assert.Equal(["Which instrument?", "Which style?"], await QuestionsAsync(new() { DeciderIds = [lina.Id, _sara.Id] }));
        Assert.Equal(["Which instrument?"], await QuestionsAsync(new() { Text = "compose" }));
        Assert.Equal(["Which instrument?"], await QuestionsAsync(new() { Source = "theme" }));
        Assert.Empty(await QuestionsAsync(new() { Source = "theme", DeciderIds = [_sara.Id] }));
        Assert.Equal(["Lina Farouk", "Sara Nasser"], (await ListAsync(_mona, new() { ProjectId = _project, Text = "flat" })).Deciders.Select(person => person.Name));
    }

    [Fact]
    public async Task The_Overview_shows_the_latest_five_and_the_tab_pages_through_the_rest()
    {
        for (int index = 1; index <= 6; index++)
            await DecideAsync(new Decided(_task, $"Question {index}?", DecisionOutcome.Answered, "Yes."));

        Assert.Equal(["Question 6?", "Question 5?", "Question 4?", "Question 3?", "Question 2?"], (await OverviewAsync(_mona, _project)).Select(item => item.Question));
        ProjectDecisions all = await ListAsync(_mona);
        Assert.Equal((6, false), (AskedOf(all).Count, all.HasMore));
    }

    [Fact]
    public async Task Deciding_while_another_request_waits_reaches_a_watcher_of_every_project_listing_the_task_above()
    {
        long other = await _mona.CreateProjectAsync("Ideas", _art);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Pick colours" }, Ct);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = other }, Ct);
        await AskAsync((child, "Still waiting?"));
        long request = await AskAsync((child, "How dark?"));
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_mona.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, other), signal.SignalAsync);

        await AnswerAsync(request, new Decided(child, "How dark?", DecisionOutcome.Answered, "Very."));

        await signal.WaitAsync();
    }

    private IProjectDecisionsService Service(TestWorkspace.Member member) => _workspace.Server.Api<IProjectDecisionsService>(member.Browser);

    private Task<ProjectDecisions> ListAsync(TestWorkspace.Member member) => ListAsync(member, new ProjectDecisionsQuery { ProjectId = _project });

    private Task<ProjectDecisions> ListAsync(TestWorkspace.Member member, ProjectDecisionsQuery query) => Service(member).GetAsync(query, Ct);

    private async Task<IEnumerable<string>> QuestionsAsync(ProjectDecisionsQuery query)
    {
        query.ProjectId = _project;
        return AskedOf(await ListAsync(_mona, query)).Select(item => item.Question);
    }

    private async Task<IReadOnlyList<ProjectDecision>> OverviewAsync(TestWorkspace.Member member, long projectId) =>
        (await _workspace.Server.Api<IProjectOverviewService>(member.Browser).GetOverviewAsync(projectId, Ct)).Decisions.Select(entry => entry.Asked!).ToList();

    private static IReadOnlyList<ProjectDecision> AskedOf(ProjectDecisions listed) => listed.Items.Select(entry => entry.Asked!).ToList();

    private async Task<long> AskAsync((long TaskId, string Question) asked, TestWorkspace.Member? decider = null)
    {
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm
        {
            TaskId = asked.TaskId,
            Question = asked.Question,
            DeciderId = (decider ?? _sara).Id,
            Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }],
        }, Ct);
        return (await _mona.Tasks.GetTaskAsync(asked.TaskId, Ct)).DecisionRequests!.Single(request => request.Rounds[^1].Question == asked.Question).Id;
    }

    private async Task DecideAsync(Decided decided)
    {
        long request = await AskAsync((decided.TaskId, decided.Question), decided.Decider);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        await AnswerAsync(request, decided);
    }

    private async Task AnswerAsync(long requestId, Decided decided)
    {
        TestWorkspace.Member decider = decided.Decider ?? _sara;
        DecisionRequestView request = (await decider.Tasks.GetTaskAsync(decided.TaskId, Ct)).DecisionRequests!.Single(item => item.Id == requestId);
        await decider.DecisionRequests.DecideAsync(new DecideForm
        {
            TaskId = decided.TaskId,
            DecisionRequestId = requestId,
            Version = request.Version,
            Outcome = decided.Outcome,
            OptionId = decided.Outcome == DecisionOutcome.OptionPicked ? request.Rounds[^1].Options[0].Id : null,
            Answer = decided.Answer,
        }, Ct);
    }

    private sealed record Decided(long TaskId, string Question, DecisionOutcome Outcome, string Answer, TestWorkspace.Member? Decider = null);
}
