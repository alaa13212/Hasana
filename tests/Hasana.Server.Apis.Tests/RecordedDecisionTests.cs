using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Inbox;
using Hasana.Application.Intake;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class RecordedDecisionTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _lina = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _omar = null!;
    private TestWorkspace.Member _guest = null!;
    private TestWorkspace.Member _sami = null!;
    private long _art;
    private long _project;
    private long _private;
    private long _task;
    private long _secret;
    private long _pricing;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        long sales = await _workspace.CreateTeamAsync("Sales");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _lina = await _workspace.AddPersonToAsync("Lina Farouk", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (sales, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Salem");
        _guest = await _workspace.AddPersonToAsync("Huda Karim", (_art, TeamRole.Guest));
        _sami = await _workspace.AddPersonToAsync("Sami Nasser", (_art, TeamRole.Lead));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _private = await _mona.CreateProjectAsync("Secret", (_art, ProjectVisibility.Private));
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
        _secret = await _mona.QuickAddAsync(_private, "Zeppelin");
        await using (HasanaDbContext db = _workspace.Server.OpenDatabase())
        {
            db.TeamMemberships.Add(new TeamMembership { TeamId = sales, PersonId = _lina.Id, Role = TeamRole.Member });
            await db.SaveChangesAsync(Ct);
        }

        _pricing = await _sara.QuickAddAsync(await _sara.CreateProjectAsync("Pricing", (sales, ProjectVisibility.Private)), "Price list");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Anyone_who_may_change_the_project_records_and_every_reader_reads_it()
    {
        DateOnly yesterday = Today().AddDays(-1);
        long recorded = await RecordAsync(_mona, new RecordDecisionForm
        {
            ProjectId = _project,
            What = "  Ship in May  ",
            Why = "**Budget** was cut.",
            DeciderIds = [_sara.Id, _lina.Id],
            DecidedOn = yesterday,
            TaskIds = [_task],
        });

        RecordedDecisionView read = await Decisions(_omar).GetAsync(recorded, Ct);

        Assert.Equal(("Ship in May", yesterday, "Spring release", false), (read.Summary.What, read.Summary.DecidedOn, read.ProjectName, read.CanEdit));
        Assert.Equal(["Lina Farouk", "Sara Nasser"], read.Summary.Deciders.Select(person => person.Name));
        Assert.Contains("<strong>Budget</strong>", read.WhyHtml);
        Assert.Equal(string.Empty, read.Why);
        Assert.Equal([(_task, "Sketch the hero")], read.Tasks.Select(task => (task.Id!.Value, task.Name!)));
        Assert.Equal([(RecordedDecisionChangeKind.Recorded, "Mona Al-Saud")], read.History.Items.Select(change => (change.Kind, change.Actor.Name)));
        Assert.True((await Decisions(_lina).GetAsync(recorded, Ct)).CanEdit);

        foreach (TestWorkspace.Member outsider in new[] { _omar, _sara })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => RecordAsync(outsider, Form("Mine")));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Decisions(outsider).WithdrawAsync(recorded, Ct));
        }
    }

    [Fact]
    public async Task A_record_needs_what_and_a_date_not_after_today_and_only_readable_tasks_and_known_people()
    {
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingRecordedDecisionWhat, () => RecordAsync(_mona, Form("  ")));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidRecordedDecisionWhat, () => RecordAsync(_mona, Form("One\nTwo")));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingDecidedOn, () => RecordAsync(_mona, new RecordDecisionForm { ProjectId = _project, What = "Ship" }));
        await TestWorkspace.AssertRefusedAsync(Refusal.DecidedOnInFuture, () => RecordAsync(_mona, Form("Ship", form => form.DecidedOn = Today().AddDays(1))));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownPerson, () => RecordAsync(_mona, Form("Ship", form => form.DeciderIds = [999_999])));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => RecordAsync(_mona, Form("Ship", form => form.TaskIds = [_pricing])));
        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRecordedDecisionLinks, () => RecordAsync(_mona, Form("Ship", form => form.TaskIds = Enumerable.Range(1, RecordedDecisionContentBase.MAX_TASKS + 1).Select(id => (long)id).ToList())));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => RecordAsync(_omar, Form("Ship", form => form.ProjectId = _private)));
    }

    [Fact]
    public async Task A_Recorded_decision_is_never_a_task()
    {
        int tasksBefore = await CountTasksNamedShipInMayAsync();

        await RecordAsync(_mona, Form("Ship in May", form =>
        {
            form.DeciderIds = [_mona.Id];
            form.TaskIds = [_task];
        }));

        Assert.Equal(tasksBefore, await CountTasksNamedShipInMayAsync());
        MyTasks mine = await _workspace.Server.Api<IMyWorkService>(_mona.Browser).GetMyTasksAsync(new MyTasksQuery(), Ct);
        Assert.DoesNotContain(mine.YourMove.Concat(mine.WaitingOnOthers).Concat((mine.Sections ?? []).SelectMany(section => section.Tasks)), row => row.Task.Name == "Ship in May");
    }

    [Fact]
    public async Task An_edit_keeps_what_it_said_and_a_save_over_a_newer_change_is_refused()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May", form =>
        {
            form.Why = "Budget.";
            form.DeciderIds = [_lina.Id];
        }));
        RecordedDecisionEditForm mine = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        RecordedDecisionEditForm hers = RecordedDecisionEditForm.Of(await Decisions(_lina).GetAsync(recorded, Ct));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));

        hers.What = "Ship in June";
        hers.DeciderIds = [_sara.Id];
        hers.DecidedOn = Today().AddDays(-3);
        await Decisions(_lina).EditAsync(hers, Ct);
        mine.What = "Ship in July";

        await TestWorkspace.AssertRefusedAsync(Refusal.RecordedDecisionChanged, () => Decisions(_mona).EditAsync(mine, Ct));
        RecordedDecisionView read = await Decisions(_mona).GetAsync(recorded, Ct);
        Assert.Equal(("Ship in June", "Sara Nasser"), (read.Summary.What, Assert.Single(read.Summary.Deciders).Name));
        RecordedDecisionChangeView edited = read.History.Items[0];
        Assert.Equal((RecordedDecisionChangeKind.Edited, "Lina Farouk", "Ship in May", Today()), (edited.Kind, edited.Actor.Name, edited.FromWhat, edited.FromDecidedOn));
        Assert.Equal(["Lina Farouk"], edited.FromDeciders);
        Assert.True(edited.HasWhyBefore);
        Assert.Contains("Budget.", await Decisions(_omar).GetWhyBeforeAsync(edited.Id, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRecordedDecision, () => Decisions(_omar).GetWhyBeforeAsync(read.History.Items[1].Id, Ct));

        RecordedDecisionEditForm unchanged = RecordedDecisionEditForm.Of(read);
        unchanged.SeenChangeId = 0;
        await Decisions(_mona).EditAsync(unchanged, Ct);
        Assert.Equal(2, (await Decisions(_mona).GetAsync(recorded, Ct)).History.Items.Count);
    }

    [Fact]
    public async Task Two_editing_at_once_keep_one_and_refuse_the_other()
    {
        for (int round = 0; round < 5; round++)
        {
            long recorded = await RecordAsync(_mona, Form($"Round {round}"));
            RecordedDecisionEditForm left = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
            RecordedDecisionEditForm right = RecordedDecisionEditForm.Of(await Decisions(_lina).GetAsync(recorded, Ct));
            left.What = "Left";
            right.What = "Right";

            Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Decisions(_mona).EditAsync(left, Ct)), TestWorkspace.OutcomeAsync(() => Decisions(_lina).EditAsync(right, Ct)));

            Assert.Equal([null, Refusal.RecordedDecisionChanged], outcomes.Order());
        }
    }

    [Fact]
    public async Task A_link_to_a_task_the_reader_may_not_read_shows_as_private_and_an_edit_keeps_it()
    {
        long open = await _mona.QuickAddAsync(_project, "Print posters");
        long recorded = await RecordAsync(_lina, Form("Ship in May", form => form.TaskIds = [_pricing, open]));

        RecordedDecisionView seen = await Decisions(_mona).GetAsync(recorded, Ct);
        Assert.Equal([("Print posters", false), (null, true)], seen.Tasks.OrderBy(task => task.IsPrivate).Select(task => (task.Name, task.IsPrivate)));

        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(seen);
        edit.What = "Ship in June";
        await Decisions(_mona).EditAsync(edit, Ct);

        Assert.Equal(2, (await Decisions(_lina).GetAsync(recorded, Ct)).Tasks.Count(task => !task.IsPrivate));
        Assert.Equal([recorded], (await Decisions(_omar).GetForTaskAsync(open, Ct)).Select(decision => decision.Id));
    }

    [Fact]
    public async Task Withdrawing_folds_it_with_who_and_when_and_reinstating_brings_it_back_both_in_the_Project_activity()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        DateTimeOffset withdrawnAt = _workspace.Server.Clock.GetUtcNow();

        await Decisions(_lina).WithdrawAsync(recorded, Ct);
        await Decisions(_lina).WithdrawAsync(recorded, Ct);

        ProjectDecisions tab = await TabAsync(_omar);
        Assert.Empty(tab.Items);
        RecordedDecisionSummary withdrawn = Assert.Single(tab.Withdrawn.Items);
        Assert.Equal(("Lina Farouk", withdrawnAt), (withdrawn.WithdrawnBy!.Name, withdrawn.WithdrawnAt!.Value));

        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(5));
        await Decisions(_mona).ReinstateAsync(recorded, Ct);

        tab = await TabAsync(_omar);
        Assert.Equal(recorded, Assert.Single(tab.Items).Recorded!.Id);
        Assert.Empty(tab.Withdrawn.Items);
        Assert.Equal([RecordedDecisionChangeKind.Reinstated, RecordedDecisionChangeKind.Withdrawn, RecordedDecisionChangeKind.Recorded],
            (await Decisions(_mona).GetAsync(recorded, Ct)).History.Items.Select(change => change.Kind));
        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetActivityAsync(_project, Ct);
        Assert.Equal(
            [(ProjectActivityKind.DecisionReinstated, "Mona Al-Saud"), (ProjectActivityKind.DecisionWithdrawn, "Lina Farouk"), (ProjectActivityKind.DecisionRecorded, "Mona Al-Saud")],
            activity.Select(entry => (entry.Kind, entry.Actor.Name)));
        Assert.All(activity, entry => Assert.Equal("Ship in May", entry.ToLabelOrName));
    }

    [Fact]
    public async Task Two_withdrawing_at_once_record_it_once()
    {
        for (int round = 0; round < 5; round++)
        {
            long recorded = await RecordAsync(_mona, Form($"Round {round}"));

            await Task.WhenAll(Decisions(_mona).WithdrawAsync(recorded, Ct), Decisions(_lina).WithdrawAsync(recorded, Ct));
        }

        IReadOnlyList<ProjectActivityView> activity = await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct);
        Assert.Equal(5, activity.Count(entry => entry.Kind == ProjectActivityKind.DecisionWithdrawn));
    }

    [Fact]
    public async Task The_tab_lists_Recorded_decisions_among_task_Decisions_newest_first_and_filters_them()
    {
        long older = await RecordAsync(_mona, Form("Print on recycled paper", form =>
        {
            form.DecidedOn = Today().AddDays(-2);
            form.DeciderIds = [_lina.Id];
            form.Why = "Cheaper stock.";
        }));
        await DecideAsync(_task, "Which style?");
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long newer = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [_task]));

        ProjectDecisions tab = await TabAsync(_omar);

        Assert.Equal(["recorded-" + newer, "asked", "recorded-" + older], tab.Items.Select(entry => entry.Asked is null ? entry.Key : "asked"));
        Assert.Contains(tab.Deciders, person => person.Name == "Lina Farouk");
        Assert.False(tab.CanRecord);
        Assert.True((await TabAsync(_mona)).CanRecord);
        Assert.Equal([older], (await TabAsync(_omar, new ProjectDecisionsQuery { Text = "cheaper" })).Items.Select(entry => entry.Recorded!.Id));
        Assert.Equal([older], (await TabAsync(_omar, new ProjectDecisionsQuery { DeciderId = _lina.Id })).Items.Where(entry => entry.Recorded is not null).Select(entry => entry.Recorded!.Id));
        Assert.Equal([newer], (await TabAsync(_omar, new ProjectDecisionsQuery { Source = "hero" })).Items.Where(entry => entry.Recorded is not null).Select(entry => entry.Recorded!.Id));
        Assert.Equal(newer, (await _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetOverviewAsync(_project, Ct)).Decisions[0].Recorded!.Id);
    }

    [Fact]
    public async Task The_Task_pane_lists_the_Recorded_decisions_linking_it_on_projects_the_reader_may_read()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [_task]));
        long hidden = await RecordAsync(_mona, Form("Keep it quiet", form =>
        {
            form.ProjectId = _private;
            form.TaskIds = [_task];
        }));
        await Decisions(_mona).WithdrawAsync(hidden, Ct);

        Assert.Equal([recorded], (await Decisions(_omar).GetForTaskAsync(_task, Ct)).Select(decision => decision.Id));
        Assert.Equal([(recorded, false), (hidden, true)], (await Decisions(_mona).GetForTaskAsync(_task, Ct)).Select(decision => (decision.Id, decision.IsWithdrawn)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => Decisions(_omar).GetForTaskAsync(_secret, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRecordedDecision, () => Decisions(_omar).GetAsync(hidden, Ct));
    }

    [Fact]
    public async Task Each_task_it_comes_to_link_tells_so_in_its_activity_to_readers_of_the_project()
    {
        long open = await _mona.QuickAddAsync(_project, "Print posters");
        long recorded = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [_task]));
        await RecordAsync(_mona, Form("Keep it quiet", form =>
        {
            form.ProjectId = _private;
            form.TaskIds = [_task];
        }));
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        edit.TaskIds = [_task, open];
        await Decisions(_mona).EditAsync(edit, Ct);

        Assert.Equal(["Keep it quiet", "Ship in May"], (await LinkedInActivityAsync(_mona, _task)).Order());
        Assert.Equal(["Ship in May"], await LinkedInActivityAsync(_omar, _task));
        Assert.Equal(["Ship in May"], await LinkedInActivityAsync(_omar, open));
    }

    [Fact]
    public async Task Those_mentioned_in_why_are_told_and_Followers_of_linked_tasks_are_not()
    {
        await _workspace.Server.Api<IFollowerService>(_lina.Browser).FollowTaskAsync(_task, Ct);
        long recorded = await RecordAsync(_mona, Form("Ship in May", form =>
        {
            form.Why = $"Ask [Omar](hasana:person/{_omar.Id}).";
            form.TaskIds = [_task];
        }));

        InboxItemView told = Assert.Single(await ToldAsync(_omar));
        Assert.Equal((NoticeKind.MentionedInRecordedDecision, _project), (told.Kind, told.ProjectId));
        Assert.Empty(await ToldAsync(_lina));

        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        edit.Why = $"Ask [Omar](hasana:person/{_omar.Id}) and [Sara](hasana:person/{_sara.Id}).";
        await Decisions(_mona).EditAsync(edit, Ct);

        Assert.Single(await ToldAsync(_omar));
        Assert.Equal(NoticeKind.MentionedInRecordedDecision, Assert.Single(await ToldAsync(_sara)).Kind);
        Assert.Empty(await ToldAsync(_lina));
    }

    [Fact]
    public async Task Attachments_go_on_the_decision_with_its_history_and_never_among_Key_resources()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May"));
        IAttachmentService attachments = _workspace.Server.Api<IAttachmentService>(_mona.Browser);

        long minutes = await attachments.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { ProjectId = _project, RecordedDecisionId = recorded }, Url = "https://example.com/minutes", Name = "Minutes" }, Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => _workspace.Server.Api<IAttachmentService>(_omar.Browser)
            .AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { ProjectId = _project, RecordedDecisionId = recorded }, Url = "https://example.com/x" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRecordedDecision, () => attachments
            .AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { ProjectId = _private, RecordedDecisionId = recorded }, Url = "https://example.com/x" }, Ct));

        Assert.Equal(["Minutes"], (await Decisions(_omar).GetAsync(recorded, Ct)).Attachments.Select(file => file.Name));
        Assert.Empty((await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_project, Ct)).KeyResources);
        await attachments.RemoveAsync(minutes, Ct);

        RecordedDecisionView read = await Decisions(_mona).GetAsync(recorded, Ct);
        Assert.Empty(read.Attachments);
        Assert.Equal([(RecordedDecisionChangeKind.AttachmentRemoved, "Minutes"), (RecordedDecisionChangeKind.AttachmentAdded, "Minutes")],
            read.History.Items.Take(2).Select(change => (change.Kind, change.AttachmentName!)));
        Assert.DoesNotContain(await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetActivityAsync(_project, Ct), entry => entry.Kind != ProjectActivityKind.DecisionRecorded);
    }

    [Fact]
    public async Task Recording_and_withdrawing_reach_who_watches_the_project_and_the_linked_task()
    {
        ChangeSignal project = new();
        ChangeSignal task = new();
        await using IAsyncDisposable watchProject = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), project.SignalAsync);
        await using IAsyncDisposable watchTask = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Task, _task), task.SignalAsync);

        long recorded = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [_task]));
        await project.WaitAsync();
        await task.WaitAsync();
        await Decisions(_mona).WithdrawAsync(recorded, Ct);
        await project.WaitAsync();
        await task.WaitAsync();
    }

    [Fact]
    public async Task Who_may_not_change_the_project_and_a_Guest_are_refused_every_change()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May"));
        await Decisions(_mona).WithdrawAsync(recorded, Ct);
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        edit.What = "Mine";

        foreach (TestWorkspace.Member refused in new[] { _omar, _sara, _guest })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => RecordAsync(refused, Form("Mine")));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Decisions(refused).EditAsync(edit, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => Decisions(refused).ReinstateAsync(recorded, Ct));
        }

        Assert.False((await Decisions(_guest).GetAsync(recorded, Ct)).CanEdit);
        Assert.Equal("Ship in May", (await Decisions(_mona).GetAsync(recorded, Ct)).Summary.What);
    }

    [Fact]
    public async Task A_record_names_at_most_the_most_deciders()
    {
        List<long> many = Enumerable.Range(1, RecordedDecisionContentBase.MAX_DECIDERS + 1).Select(id => (long)id).ToList();

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRecordedDecisionLinks, () => RecordAsync(_mona, Form("Ship", form => form.DeciderIds = many)));
    }

    [Fact]
    public async Task An_edit_counts_the_links_the_editor_may_not_read_toward_the_most_tasks()
    {
        List<long> open = [];
        for (int index = 0; index < RecordedDecisionContentBase.MAX_TASKS; index++)
            open.Add(await _mona.QuickAddAsync(_project, $"Poster {index}"));

        long recorded = await RecordAsync(_lina, Form("Ship in May", form => form.TaskIds = [_pricing, .. open.Take(RecordedDecisionContentBase.MAX_TASKS - 1)]));
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        edit.TaskIds = open;

        await TestWorkspace.AssertRefusedAsync(Refusal.TooManyRecordedDecisionLinks, () => Decisions(_mona).EditAsync(edit, Ct));
    }

    [Fact]
    public async Task An_edit_keeps_the_tasks_it_linked_and_unlinked_and_names_those_the_reader_may_not_read_private()
    {
        long recorded = await RecordAsync(_lina, Form("Ship in May", form => form.TaskIds = [_task]));
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_lina).GetAsync(recorded, Ct));
        edit.TaskIds = [_pricing];

        await Decisions(_lina).EditAsync(edit, Ct);

        RecordedDecisionChangeView seenByLina = (await Decisions(_lina).GetAsync(recorded, Ct)).History.Items[0];
        Assert.Equal(RecordedDecisionChangeKind.Edited, seenByLina.Kind);
        Assert.Equal(["Price list"], seenByLina.Linked!.Select(task => task.Name));
        Assert.Equal(["Sketch the hero"], seenByLina.Unlinked!.Select(task => task.Name));
        RecordedDecisionChangeView seenByMona = (await Decisions(_mona).GetAsync(recorded, Ct)).History.Items[0];
        Assert.True(Assert.Single(seenByMona.Linked!).IsPrivate);
        Assert.Equal(_task, Assert.Single(seenByMona.Unlinked!).Id);
    }

    [Fact]
    public async Task An_edit_that_keeps_the_date_keeps_its_place_in_the_list()
    {
        long first = await RecordAsync(_mona, Form("Ship in May"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await RecordAsync(_mona, Form("Print posters"));
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(first, Ct));
        edit.What = "Ship in June";

        await Decisions(_mona).EditAsync(edit, Ct);

        Assert.Equal([second, first], (await TabAsync(_omar)).Items.Select(entry => entry.Recorded!.Id));
    }

    [Fact]
    public async Task A_save_refused_over_a_newer_change_replaces_it_when_sent_again_with_the_change_it_now_saw()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May"));
        RecordedDecisionEditForm mine = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        RecordedDecisionEditForm hers = RecordedDecisionEditForm.Of(await Decisions(_lina).GetAsync(recorded, Ct));
        hers.What = "Ship in June";
        await Decisions(_lina).EditAsync(hers, Ct);
        mine.What = "Ship in July";
        await TestWorkspace.AssertRefusedAsync(Refusal.RecordedDecisionChanged, () => Decisions(_mona).EditAsync(mine, Ct));

        mine.SeenChangeId = (await Decisions(_mona).GetAsync(recorded, Ct)).LatestChangeId;
        await Decisions(_mona).EditAsync(mine, Ct);

        RecordedDecisionView read = await Decisions(_omar).GetAsync(recorded, Ct);
        Assert.Equal("Ship in July", read.Summary.What);
        Assert.Equal([("Mona Al-Saud", "Ship in June"), ("Lina Farouk", "Ship in May")], read.History.Items.Take(2).Select(change => (change.Actor.Name, change.FromWhat)));
    }

    [Fact]
    public async Task An_edit_racing_a_withdraw_is_refused_or_kept_and_the_withdraw_always_holds()
    {
        for (int round = 0; round < 5; round++)
        {
            long recorded = await RecordAsync(_mona, Form($"Round {round}"));
            RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
            edit.What = "Edited";

            Refusal?[] outcomes = await Task.WhenAll(TestWorkspace.OutcomeAsync(() => Decisions(_mona).EditAsync(edit, Ct)), TestWorkspace.OutcomeAsync(() => Decisions(_lina).WithdrawAsync(recorded, Ct)));

            Assert.Null(outcomes[1]);
            Assert.Contains(outcomes[0], new Refusal?[] { null, Refusal.RecordedDecisionChanged });
            RecordedDecisionView read = await Decisions(_mona).GetAsync(recorded, Ct);
            Assert.True(read.Summary.IsWithdrawn);
            Assert.Single(read.History.Items, change => change.Kind == RecordedDecisionChangeKind.Withdrawn);
            Assert.Equal(outcomes[0] is null ? "Edited" : $"Round {round}", read.Summary.What);
        }
    }

    [Fact]
    public async Task The_history_comes_a_page_at_a_time_newest_first()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May"));
        for (int round = 0; round < RecordedDecisionHistory.PAGE_SIZE / 2; round++)
        {
            await Decisions(_mona).WithdrawAsync(recorded, Ct);
            await Decisions(_mona).ReinstateAsync(recorded, Ct);
        }

        RecordedDecisionHistory newest = (await Decisions(_omar).GetAsync(recorded, Ct)).History;
        RecordedDecisionHistory earlier = await Decisions(_omar).GetHistoryAsync(new RecordedDecisionHistoryQuery { RecordedDecisionId = recorded, BeforeChangeId = newest.Items[^1].Id }, Ct);

        Assert.Equal((RecordedDecisionHistory.PAGE_SIZE, true, RecordedDecisionChangeKind.Reinstated), (newest.Items.Count, newest.HasMore, newest.Items[0].Kind));
        Assert.Equal((RecordedDecisionChangeKind.Recorded, false), (Assert.Single(earlier.Items).Kind, earlier.HasMore));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownRecordedDecision, () => Decisions(_sara).GetHistoryAsync(new RecordedDecisionHistoryQuery { RecordedDecisionId = 999_999 }, Ct));
    }

    [Fact]
    public async Task The_tab_names_the_first_linked_task_and_counts_them_and_counts_and_pages_the_withdrawn()
    {
        long open = await _mona.QuickAddAsync(_project, "Print posters");
        long linked = await RecordAsync(_lina, Form("Ship in May", form => form.TaskIds = [_pricing, open, _task]));
        long hidden = await RecordAsync(_lina, Form("Price it", form => form.TaskIds = [_pricing]));
        for (int index = 0; index < ProjectDecisionsQuery.PAGE_SIZE + 1; index++)
            await Decisions(_mona).WithdrawAsync(await RecordAsync(_mona, Form($"Dropped {index}")), Ct);

        ProjectDecisions tab = await TabAsync(_omar);

        RecordedDecisionSummary shown = tab.Items.Single(entry => entry.Recorded?.Id == linked).Recorded!;
        Assert.Equal((_task, 3), (shown.FirstTask!.Id!.Value, shown.TaskCount));
        RecordedDecisionSummary privateOnly = tab.Items.Single(entry => entry.Recorded?.Id == hidden).Recorded!;
        Assert.Equal((true, 1), (privateOnly.FirstTask!.IsPrivate, privateOnly.TaskCount));
        Assert.Equal((ProjectDecisionsQuery.PAGE_SIZE, ProjectDecisionsQuery.PAGE_SIZE + 1, true), (tab.Withdrawn.Items.Count, tab.Withdrawn.Count, tab.Withdrawn.HasMore));
        ProjectDecisions more = await TabAsync(_omar, new ProjectDecisionsQuery { WithdrawnPages = 2 });
        Assert.Equal((ProjectDecisionsQuery.PAGE_SIZE + 1, false), (more.Withdrawn.Items.Count, more.Withdrawn.HasMore));
        Assert.Equal(1, (await TabAsync(_omar, new ProjectDecisionsQuery { Text = "dropped 50" })).Withdrawn.Count);
    }

    [Fact]
    public async Task A_mention_of_a_team_tells_its_lead_and_a_mention_of_who_may_not_read_a_Private_project_tells_no_one()
    {
        await RecordAsync(_mona, Form("Ship in May", form => form.Why = $"Ask [Art](hasana:team/{_art})."));

        InboxItemView told = Assert.Single(await ToldAsync(_sami));
        Assert.Equal((NoticeKind.MentionedYourTeamInRecordedDecision, _project), (told.Kind, told.ProjectId));

        await RecordAsync(_mona, Form("Keep it quiet", form =>
        {
            form.ProjectId = _private;
            form.Why = $"Ask [Omar](hasana:person/{_omar.Id}).";
        }));

        Assert.Empty(await ToldAsync(_omar));
    }

    [Fact]
    public async Task An_attachment_taken_off_a_decision_is_listed_as_deleted_from_it_and_restored_onto_it()
    {
        long recorded = await RecordAsync(_mona, Form("Ship in May"));
        IAttachmentService attachments = _workspace.Server.Api<IAttachmentService>(_mona.Browser);
        long minutes = await attachments.AddLinkAsync(new NewLinkForm { Place = new AttachmentPlace { ProjectId = _project, RecordedDecisionId = recorded }, Url = "https://example.com/minutes", Name = "Minutes" }, Ct);
        await attachments.RemoveAsync(minutes, Ct);
        IDeletionService deletion = _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser);

        DeletedItem deleted = Assert.Single(await deletion.GetDeletedAsync(Ct), item => item.Kind == DeletedKind.Attachment && item.Id == minutes);
        Assert.Equal("Ship in May", deleted.WithinName);
        await deletion.RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Attachment, Id = minutes }, Ct);

        RecordedDecisionView read = await Decisions(_mona).GetAsync(recorded, Ct);
        Assert.Equal(["Minutes"], read.Attachments.Select(file => file.Name));
        Assert.Equal((RecordedDecisionChangeKind.AttachmentRestored, "Minutes"), (read.History.Items[0].Kind, read.History.Items[0].AttachmentName));
        Assert.Empty((await _workspace.Server.Api<IProjectOverviewService>(_mona.Browser).GetOverviewAsync(_project, Ct)).KeyResources);
    }

    [Fact]
    public async Task A_link_to_a_task_merged_as_a_duplicate_follows_it_to_the_task_it_merged_into()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Sketch the hero again");
        long both = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [duplicate, _task]));
        long only = await RecordAsync(_mona, Form("Print in June", form => form.TaskIds = [duplicate]));

        await MergeAsync(duplicate, _task);

        RecordedDecisionView read = await Decisions(_omar).GetAsync(both, Ct);
        Assert.Equal([(_task, "Sketch the hero")], read.Tasks.Select(task => (task.Id!.Value, task.Name!)));
        Assert.Equal([(_task, "Sketch the hero")], (await Decisions(_omar).GetAsync(only, Ct)).Tasks.Select(task => (task.Id!.Value, task.Name!)));
        Assert.Equal([only, both], (await Decisions(_omar).GetForTaskAsync(_task, Ct)).Select(decision => decision.Id));
        Assert.Equal([("Print in June", "Sketch the hero", 1), ("Ship in May", "Sketch the hero", 1)],
            (await TabAsync(_omar)).Items.Select(entry => entry.Recorded!).Select(recorded => (recorded.What, recorded.FirstTask!.Name, recorded.TaskCount)));
        Assert.Equal([only], (await TabAsync(_omar, new ProjectDecisionsQuery { Source = "Sketch the hero", Text = "June" })).Items.Select(entry => entry.Recorded!.Id));

        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(only, Ct));
        edit.What = "Print in July";
        await Decisions(_mona).EditAsync(edit, Ct);

        RecordedDecisionView edited = await Decisions(_mona).GetAsync(only, Ct);
        Assert.Equal([_task], edited.Tasks.Select(task => task.Id!.Value));
        Assert.Equal((RecordedDecisionChangeKind.Edited, 0, 0), (edited.History.Items[0].Kind, edited.History.Items[0].Linked!.Count, edited.History.Items[0].Unlinked!.Count));
    }

    [Fact]
    public async Task A_link_to_a_task_merged_into_one_the_reader_may_not_read_shows_as_private()
    {
        long duplicate = await _mona.QuickAddAsync(_project, "Zeppelin again");
        long recorded = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [duplicate]));

        await MergeAsync(duplicate, _secret);

        RecordedDecisionTaskView seen = Assert.Single((await Decisions(_omar).GetAsync(recorded, Ct)).Tasks);
        Assert.Equal((null, null, true, false), (seen.Id, seen.Name, seen.IsPrivate, seen.IsDeleted));
        Assert.Equal([(_secret, "Zeppelin")], (await Decisions(_mona).GetAsync(recorded, Ct)).Tasks.Select(task => (task.Id!.Value, task.Name!)));
    }

    [Fact]
    public async Task A_link_to_a_deleted_task_shows_as_deleted_to_every_reader_and_an_edit_keeps_it()
    {
        long open = await _mona.QuickAddAsync(_project, "Print posters");
        long recorded = await RecordAsync(_mona, Form("Ship in May", form => form.TaskIds = [open, _task]));
        RecordedDecisionEditForm unlink = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        unlink.TaskIds = [open];
        await Decisions(_mona).EditAsync(unlink, Ct);
        long gone = await _mona.QuickAddAsync(_project, "Gone");
        long other = await RecordAsync(_mona, Form("Print in June", form => form.TaskIds = [gone]));

        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(open, Ct);
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(_task, Ct);
        await _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(gone, Ct);

        foreach (TestWorkspace.Member reader in new[] { _mona, _omar })
        {
            RecordedDecisionView read = await Decisions(reader).GetAsync(recorded, Ct);
            RecordedDecisionTaskView seen = Assert.Single(read.Tasks);
            Assert.Equal((null, null, true, false), (seen.Id, seen.Name, seen.IsDeleted, seen.IsPrivate));
            Assert.True(Assert.Single(read.History.Items[0].Unlinked!).IsDeleted);
        }

        RecordedDecisionEditForm edit = RecordedDecisionEditForm.Of(await Decisions(_mona).GetAsync(recorded, Ct));
        edit.What = "Ship in June";
        await Decisions(_mona).EditAsync(edit, Ct);
        Assert.True(Assert.Single((await Decisions(_mona).GetAsync(recorded, Ct)).Tasks).IsDeleted);
        Assert.True((await TabAsync(_omar)).Items.Single(entry => entry.Recorded?.Id == other).Recorded!.FirstTask!.IsDeleted);

        await _workspace.Server.Api<IDeletionService>(_workspace.Admin.Browser).RestoreAsync(new DeletedItemForm { Kind = DeletedKind.Task, Id = open }, Ct);
        Assert.Equal(["Print posters"], (await Decisions(_omar).GetAsync(recorded, Ct)).Tasks.Select(task => task.Name));
    }

    [Fact]
    public async Task A_completed_project_takes_new_decisions()
    {
        await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).PostAsync(new NewStatusUpdateForm
        {
            ProjectId = _project,
            Value = StatusUpdateValue.Complete,
            Title = "Done",
            CurrentProgress = "All shipped.",
            NextSteps = "None.",
        }, Ct);

        long recorded = await RecordAsync(_lina, Form("Keep the posters", form => form.TaskIds = [_task]));

        Assert.True((await TabAsync(_lina)).CanRecord);
        Assert.Equal("Keep the posters", (await Decisions(_omar).GetAsync(recorded, Ct)).Summary.What);
    }

    [Fact]
    public async Task An_archived_project_takes_new_decisions()
    {
        await _mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = _project, IsArchived = true }, Ct);

        long recorded = await RecordAsync(_lina, Form("Keep the posters", form => form.TaskIds = [_task]));

        Assert.True((await TabAsync(_lina)).CanRecord);
        Assert.Equal("Keep the posters", (await Decisions(_omar).GetAsync(recorded, Ct)).Summary.What);
        Assert.Contains((await TabAsync(_omar)).Items, entry => entry.Recorded?.Id == recorded);
    }

    private IRecordedDecisionService Decisions(TestWorkspace.Member member) => _workspace.Server.Api<IRecordedDecisionService>(member.Browser);

    private Task<long> RecordAsync(TestWorkspace.Member by, RecordDecisionForm form) => Decisions(by).RecordAsync(form, Ct);

    private RecordDecisionForm Form(string what, Action<RecordDecisionForm>? change = null)
    {
        RecordDecisionForm form = new() { ProjectId = _project, What = what, DecidedOn = Today() };
        change?.Invoke(form);
        return form;
    }

    /// <summary>Sends the task with <paramref name="duplicateId" /> to the Art Intake and merges it into the one with <paramref name="originalId" />.</summary>
    private async Task MergeAsync(long duplicateId, long originalId)
    {
        await _mona.AssignTeamAsync(duplicateId, _art);
        await _workspace.Server.Api<IIntakeService>(_sami.Browser).MergeAsync(new MergeDuplicateForm { TaskId = duplicateId, OriginalId = originalId }, Ct);
    }

    private DateOnly Today() => DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime);

    private Task<ProjectDecisions> TabAsync(TestWorkspace.Member member, ProjectDecisionsQuery? query = null)
    {
        ProjectDecisionsQuery asked = query ?? new ProjectDecisionsQuery();
        asked.ProjectId = _project;
        return _workspace.Server.Api<IProjectDecisionsService>(member.Browser).GetAsync(asked, Ct);
    }

    private async Task<IReadOnlyList<string?>> LinkedInActivityAsync(TestWorkspace.Member member, long taskId) =>
        (await _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct))
        .Where(entry => entry.Kind == ActivityKind.RecordedDecisionLinked).Select(entry => entry.To).ToList();

    private async Task<int> CountTasksNamedShipInMayAsync()
    {
        await using HasanaDbContext db = _workspace.Server.OpenDatabase();
        return await db.Tasks.IgnoreQueryFilters().CountAsync(task => task.Name == "Ship in May", Ct);
    }

    private Task<IReadOnlyList<InboxItemView>> ToldAsync(TestWorkspace.Member member) =>
        _workspace.Server.Api<IInboxService>(member.Browser).GetItemsAsync(InboxQueue.Activity, Ct);

    private async Task DecideAsync(long taskId, string question)
    {
        await _mona.DecisionRequests.AskAsync(new DecisionRequestForm
        {
            TaskId = taskId,
            Question = question,
            DeciderId = _lina.Id,
            Options = [new DecisionOptionForm { Name = "Flat" }, new DecisionOptionForm { Name = "Painted" }],
        }, Ct);
        DecisionRequestView request = (await _lina.Tasks.GetTaskAsync(taskId, Ct)).DecisionRequests!.Single(item => item.Rounds[^1].Question == question);
        await _lina.DecisionRequests.DecideAsync(new DecideForm
        {
            TaskId = taskId,
            DecisionRequestId = request.Id,
            Version = request.Version,
            Outcome = DecisionOutcome.OptionPicked,
            OptionId = request.Rounds[^1].Options[0].Id,
        }, Ct);
    }
}
