using Hasana.Application.Decisions;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

/// <summary>A Recorded decision superseding earlier Recorded decisions and task Decisions of its project.</summary>
public sealed class SupersedingDecisionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const int RACES = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _hana = null!;
    private TestWorkspace.Member _sami = null!;
    private TestWorkspace.Member _omar = null!;
    private long _project;
    private long _other;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (art, TeamRole.Member));
        _hana = await _workspace.AddPersonToAsync("Hana Saleh", (art, TeamRole.Member));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (art, TeamRole.Lead));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _project = await _mona.CreateProjectAsync("Spring release", art);
        _other = await _mona.CreateProjectAsync("Autumn release", art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        await _mona.AssignAsync(_task, _hana.Id);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_Recorded_decision_supersedes_an_earlier_one_which_folds_showing_Superseded_by()
    {
        long earlier = await RecordAsync(_mona, Form("Ship in May"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        long newer = await RecordAsync(_sami, Form("Ship in June", form => form.SupersededDecisionIds = [earlier]));

        ProjectDecisions tab = await TabAsync(_omar);
        Assert.Equal([newer], tab.Items.Select(entry => entry.Recorded!.Id));
        RecordedDecisionSummary superseded = Assert.Single(tab.Superseded.Items).Recorded!;
        Assert.Equal((earlier, new SupersedingDecisionView(newer, "Ship in June") { ProjectId = _project }, 1), (superseded.Id, superseded.SupersededBy, tab.Superseded.Count));
        Assert.Equal(new SupersedingDecisionView(newer, "Ship in June") { ProjectId = _project }, (await Decisions(_omar).GetAsync(earlier, Ct)).Summary.SupersededBy);
        Assert.Equal([new SupersededDecisionView(earlier, null, "Ship in May")], (await Decisions(_omar).GetAsync(newer, Ct)).Supersedes);
        Assert.Contains(await ActivityAsync(), entry => entry is { Kind: ProjectActivityKind.DecisionSuperseded, FromLabelOrName: "Ship in May", ToLabelOrName: "Ship in June" });
        Assert.DoesNotContain((await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetOverviewAsync(_project, Ct)).Decisions, entry => entry.Recorded?.Id == earlier);
    }

    [Fact]
    public async Task A_superseded_task_Decision_is_marked_on_the_task_and_its_decider_asker_and_assignee_are_told()
    {
        long requestId = await DecideAsync(_task, "Which style?");

        long newer = await RecordAsync(_sami, Form("Paint it", form => form.SupersededRequestIds = [requestId]));

        DecisionRequestView decided = Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);
        Assert.Equal((true, new SupersedingDecisionView(newer, "Paint it") { ProjectId = _project }), (decided.IsSuperseded, decided.SupersededBy));
        ProjectDecision superseded = Assert.Single((await TabAsync(_omar)).Superseded.Items).Asked!;
        Assert.Equal((requestId, newer), (superseded.RequestId, superseded.SupersededBy!.Id));
        foreach (TestWorkspace.Member told in new[] { _mona, _lina, _hana })
            Assert.Equal(1, await _workspace.ToldAsync(told, NoticeKind.DecisionSuperseded));

        Assert.Equal(0, await _workspace.ToldAsync(_sami, NoticeKind.DecisionSuperseded));
        Assert.Equal([new SupersededDecisionView(null, requestId, "Which style?", _task, "Sketch the hero")], (await Decisions(_omar).GetAsync(newer, Ct)).Supersedes);
    }

    [Fact]
    public async Task What_supersedes_a_task_Decision_from_a_private_project_is_named_only_to_who_may_read_that_project()
    {
        long requestId = await DecideAsync(_task, "Which style?");
        long art = (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project }, Ct)).TeamId;
        long secret = await _mona.CreateProjectAsync("Secret release", (art, ItemVisibility.Private));
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = secret }, Ct);

        long newer = await RecordAsync(_mona, Form("Drop the hero", form => (form.ProjectId, form.SupersededRequestIds) = (secret, [requestId])));

        SupersedingDecisionView named = new(newer, "Drop the hero") { ProjectId = secret };
        foreach ((TestWorkspace.Member reader, SupersedingDecisionView? expected) in new[] { (_mona, named), (_omar, null) })
        {
            ProjectDecisions tab = await TabAsync(reader);
            Assert.Empty(tab.Items);
            ProjectDecision listed = Assert.Single(tab.Superseded.Items).Asked!;
            Assert.Equal((requestId, expected), (listed.RequestId, listed.SupersededBy));
            DecisionRequestView onTask = Assert.Single((await reader.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!);
            Assert.Equal((true, expected), (onTask.IsSuperseded, onTask.SupersededBy));
        }
    }

    [Fact]
    public async Task Withdrawing_the_newer_restores_the_earlier_and_reinstating_supersedes_it_again_telling_the_people_each_time()
    {
        long requestId = await DecideAsync(_task, "Which style?");
        long earlier = await RecordAsync(_mona, Form("Ship in May"));
        long newer = await RecordAsync(_sami, Form("Paint it in June", form =>
        {
            form.SupersededRequestIds = [requestId];
            form.SupersededDecisionIds = [earlier];
        }));

        await Decisions(_sami).WithdrawAsync(newer, Ct);

        ProjectDecisions tab = await TabAsync(_omar);
        Assert.Empty(tab.Superseded.Items);
        Assert.Equal(["asked", "recorded-" + earlier], tab.Items.Select(entry => entry.Asked is null ? entry.Key : "asked").Order());
        Assert.False(Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).IsSuperseded);
        Assert.Null((await Decisions(_omar).GetAsync(earlier, Ct)).Summary.SupersededBy);
        foreach (TestWorkspace.Member told in new[] { _mona, _lina, _hana })
            Assert.Equal(1, await _workspace.ToldAsync(told, NoticeKind.DecisionStandsAgain));

        await Decisions(_sami).ReinstateAsync(newer, Ct);

        Assert.Equal(2, (await TabAsync(_omar)).Superseded.Count);
        Assert.True(Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).IsSuperseded);
        Assert.Equal(2, await _workspace.ToldAsync(_lina, NoticeKind.DecisionSuperseded));
    }

    [Fact]
    public async Task Only_standing_decisions_of_the_same_project_may_be_superseded_and_never_one_that_supersedes_it()
    {
        long withdrawn = await RecordAsync(_mona, Form("Ship in April"));
        await Decisions(_mona).WithdrawAsync(withdrawn, Ct);
        long earlier = await RecordAsync(_mona, Form("Ship in May"));
        long middle = await RecordAsync(_mona, Form("Ship in June", form => form.SupersededDecisionIds = [earlier]));
        long newest = await RecordAsync(_mona, Form("Ship in July", form => form.SupersededDecisionIds = [middle]));
        long elsewhere = await RecordAsync(_mona, Form("Elsewhere", form => form.ProjectId = _other));
        long otherTask = await _mona.QuickAddAsync(_other, "Other poster");
        long elsewhereRequest = await DecideAsync(otherTask, "Which paper?");

        await TestWorkspace.AssertRefusedAsync(Refusal.SupersededDecisionNotStanding, () => RecordAsync(_mona, Form("Again", form => form.SupersededDecisionIds = [withdrawn])));
        await TestWorkspace.AssertRefusedAsync(Refusal.SupersededDecisionNotStanding, () => RecordAsync(_mona, Form("Again", form => form.SupersededDecisionIds = [earlier])));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSupersededDecision, () => RecordAsync(_mona, Form("Again", form => form.SupersededDecisionIds = [elsewhere])));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSupersededDecision, () => RecordAsync(_mona, Form("Again", form => form.SupersededRequestIds = [elsewhereRequest])));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSupersededDecision, () => RecordAsync(_mona, Form("Again", form => form.SupersededDecisionIds = [999_999])));

        RecordedDecisionEditForm loop = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(earlier, Ct));
        loop.SupersededDecisionIds = [newest];
        await TestWorkspace.AssertRefusedAsync(Refusal.SupersedingLoop, () => Decisions(_mona).EditAsync(loop, Ct));
        RecordedDecisionEditForm self = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(newest, Ct));
        self.SupersededDecisionIds = [middle, newest];
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSupersededDecision, () => Decisions(_mona).EditAsync(self, Ct));
    }

    [Fact]
    public async Task An_edit_changes_what_it_supersedes_keeping_it_in_its_history_and_restoring_what_it_takes_off()
    {
        long requestId = await DecideAsync(_task, "Which style?");
        long earlier = await RecordAsync(_mona, Form("Ship in May"));
        long newer = await RecordAsync(_sami, Form("Paint it", form => form.SupersededDecisionIds = [earlier]));
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_sami).GetAsync(newer, Ct));
        edit.SupersededDecisionIds = [];
        edit.SupersededRequestIds = [requestId];

        await Decisions(_sami).EditAsync(edit, Ct);

        RecordedDecisionChangeView change = (await Decisions(_omar).GetAsync(newer, Ct)).History.Items[0];
        Assert.Equal(RecordedDecisionChangeKind.Edited, change.Kind);
        Assert.Equal(["Which style?"], change.Superseded!.Select(view => view.What));
        Assert.Equal(["Ship in May"], change.Unsuperseded!.Select(view => view.What));
        Assert.Null((await Decisions(_omar).GetAsync(earlier, Ct)).Summary.SupersededBy);
        Assert.True(Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).IsSuperseded);
        Assert.Equal(1, await _workspace.ToldAsync(_hana, NoticeKind.DecisionSuperseded));

        edit = RecordedDecisionEditForm.Of(await Decisions(_sami).GetAsync(newer, Ct));
        edit.SupersededRequestIds = [];
        await Decisions(_sami).EditAsync(edit, Ct);

        Assert.False(Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).IsSuperseded);
        Assert.Equal(1, await _workspace.ToldAsync(_hana, NoticeKind.DecisionStandsAgain));
    }

    [Fact]
    public async Task Reinstating_a_decision_whose_earlier_one_another_superseded_meanwhile_leaves_it_to_that_one_telling_nobody()
    {
        long requestId = await DecideAsync(_task, "Which style?");
        long earlier = await RecordAsync(_mona, Form("Ship in May"));
        long first = await RecordAsync(_sami, Form("Paint it", form => (form.SupersededDecisionIds, form.SupersededRequestIds) = ([earlier], [requestId])));
        await Decisions(_sami).WithdrawAsync(first, Ct);
        long second = await RecordAsync(_sami, Form("Print it", form => (form.SupersededDecisionIds, form.SupersededRequestIds) = ([earlier], [requestId])));

        await Decisions(_sami).ReinstateAsync(first, Ct);

        RecordedDecisionView reinstated = await Decisions(_omar).GetAsync(first, Ct);
        Assert.Empty(reinstated.Supersedes);
        RecordedDecisionChangeView change = reinstated.History.Items.First(item => item.Kind == RecordedDecisionChangeKind.Reinstated);
        Assert.Equal(["Ship in May", "Which style?"], change.Unsuperseded!.Select(view => view.What));
        Assert.Equal(new SupersedingDecisionView(second, "Print it") { ProjectId = _project }, (await Decisions(_omar).GetAsync(earlier, Ct)).Summary.SupersededBy);
        Assert.Equal(new SupersedingDecisionView(second, "Print it") { ProjectId = _project }, Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).SupersededBy);
        Assert.Equal(2, await _workspace.ToldAsync(_hana, NoticeKind.DecisionSuperseded));

        await Decisions(_sami).WithdrawAsync(second, Ct);

        Assert.False(Assert.Single((await _hana.Tasks.GetTaskAsync(_task, Ct)).DecisionRequests!).IsSuperseded);
        Assert.Null((await Decisions(_omar).GetAsync(earlier, Ct)).Summary.SupersededBy);
        Assert.Equal(2, await _workspace.ToldAsync(_hana, NoticeKind.DecisionStandsAgain));
    }

    [Fact]
    public async Task Reinstating_a_decision_while_another_supersedes_its_earlier_one_leaves_that_superseded_by_one()
    {
        foreach (int race in Enumerable.Range(0, RACES))
        {
            long earlier = await RecordAsync(_mona, Form($"Ship in May {race}"));
            long first = await RecordAsync(_sami, Form($"Ship in June {race}", form => form.SupersededDecisionIds = [earlier]));
            await Decisions(_sami).WithdrawAsync(first, Ct);

            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => RecordAsync(_mona, Form($"Ship in July {race}", form => form.SupersededDecisionIds = [earlier]))),
                TestWorkspace.OutcomeAsync(() => Decisions(_sami).ReinstateAsync(first, Ct)));

            Assert.Null(outcomes[1]);
            string expected = outcomes[0] is null ? $"Ship in July {race}" : $"Ship in June {race}";
            Assert.Contains(outcomes[0], new Refusal?[] { null, Refusal.SupersededDecisionNotStanding });
            Assert.Equal(expected, (await Decisions(_omar).GetAsync(earlier, Ct)).Summary.SupersededBy?.What);
            Assert.Equal(outcomes[0] is null ? [] : [$"Ship in May {race}"], (await Decisions(_omar).GetAsync(first, Ct)).Supersedes.Select(view => view.What));
        }
    }

    [Fact]
    public async Task Superseding_a_task_Decision_reaches_who_watches_the_task()
    {
        long requestId = await DecideAsync(_task, "Which style?");
        ChangeSignal task = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_hana.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), task.SignalAsync);

        long newer = await RecordAsync(_sami, Form("Paint it", form => form.SupersededRequestIds = [requestId]));
        await task.WaitAsync();
        await Decisions(_sami).WithdrawAsync(newer, Ct);
        await task.WaitAsync();
    }

    [Fact]
    public async Task Two_people_superseding_the_same_decisions_at_once_leaves_them_superseded_by_one()
    {
        foreach (int race in Enumerable.Range(0, RACES))
        {
            long requestId = await DecideAsync(_task, $"Which style {race}?");
            long earlier = await RecordAsync(_mona, Form($"Ship in May {race}"));

            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => RecordAsync(_mona, Form($"Ship in June {race}", form => (form.SupersededDecisionIds, form.SupersededRequestIds) = ([earlier], [requestId])))),
                TestWorkspace.OutcomeAsync(() => RecordAsync(_sami, Form($"Ship in July {race}", form => (form.SupersededDecisionIds, form.SupersededRequestIds) = ([earlier], [requestId])))));

            Assert.Equal([null, Refusal.SupersededDecisionNotStanding], outcomes.Order());
            ProjectDecisions tab = await TabAsync(_omar, $"{race}");
            Assert.Equal(2, tab.Superseded.Count);
            Assert.Single(tab.Items);
            Assert.Equal(race + 1, await _workspace.ToldAsync(_hana, NoticeKind.DecisionSuperseded));
        }
    }

    [Fact]
    public async Task Superseding_a_decision_while_another_withdraws_it_leaves_it_withdrawn_and_superseded_only_if_it_stood()
    {
        foreach (int race in Enumerable.Range(0, RACES))
        {
            long earlier = await RecordAsync(_mona, Form($"Ship in May {race}"));

            Refusal?[] outcomes = await Task.WhenAll(
                TestWorkspace.OutcomeAsync(() => RecordAsync(_sami, Form($"Ship in June {race}", form => form.SupersededDecisionIds = [earlier]))),
                TestWorkspace.OutcomeAsync(() => Decisions(_mona).WithdrawAsync(earlier, Ct)));

            Assert.Null(outcomes[1]);
            RecordedDecisionView read = await Decisions(_omar).GetAsync(earlier, Ct);
            Assert.NotNull(read.Summary.WithdrawnAt);
            if (outcomes[0] is null)
                Assert.Equal($"Ship in June {race}", read.Summary.SupersededBy?.What);
            else
                Assert.Equal((Refusal.SupersededDecisionNotStanding, null), (outcomes[0], read.Summary.SupersededBy));
        }
    }

    private IRecordedDecisionService Decisions(TestWorkspace.Member member) => _workspace.Server.Api<IRecordedDecisionService>(member.Browser);

    private Task<long> RecordAsync(TestWorkspace.Member by, RecordDecisionForm form) => Decisions(by).RecordAsync(form, Ct);

    private RecordDecisionForm Form(string what, Action<RecordDecisionForm>? change = null)
    {
        RecordDecisionForm form = new() { ProjectId = _project, What = what, DecidedOn = DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime) };
        change?.Invoke(form);
        return form;
    }

    private Task<ProjectDecisions> TabAsync(TestWorkspace.Member member, string text = "") =>
        _workspace.Server.Api<IProjectDecisionsService>(member.Browser).GetAsync(new ProjectDecisionsQuery { ProjectId = _project, Text = text }, Ct);

    private Task<IReadOnlyList<ProjectActivityView>> ActivityAsync() => _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetActivityAsync(_project, Ct);

    /// <summary>Has Mona ask Lina a Decision request on the task and Lina pick its first option, and returns the request's id.</summary>
    private Task<long> DecideAsync(long taskId, string question) => _mona.AskDecidedAsync(taskId, (question, _lina));
}
