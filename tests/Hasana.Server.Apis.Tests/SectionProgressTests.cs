using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Server.Apis.Tests;

public sealed class SectionProgressTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _project;
    private long _design;

    public async ValueTask InitializeAsync() => await FillAsync(await TestWorkspace.StartAsync(postgres));

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Each_task_of_a_section_is_in_one_part_with_an_open_late_one_in_late_whatever_its_status_and_a_paused_one_never()
    {
        await AddAsync(_design, ("Done", WorkStatus.Done));
        await AddAsync(_design, ("Approved", WorkStatus.Approved));
        await LateAsync(await AddAsync(_design, ("Rejected after its date", WorkStatus.Rejected)));
        await AddAsync(_design, ("In review", WorkStatus.InReview));
        await AddAsync(_design, ("Sent back", WorkStatus.ChangesRequested));
        await LateAsync(await AddAsync(_design, ("Sent back and late", WorkStatus.ReviewRejected)));
        await AddAsync(_design, ("To decide", WorkStatus.AwaitingDecision));
        await LateAsync(await AddAsync(_design, ("To decide and late", WorkStatus.AwaitingDecision)));
        await LateAsync(await AddAsync(_design, ("Late", WorkStatus.InProgress)));
        long paused = await AddAsync(_design, ("Paused", WorkStatus.InReview));
        await LateAsync(paused);
        await _workspace.PauseAsync(paused);
        await AddAsync(_design, ("To do", WorkStatus.ToDo));

        SectionProgress design = Assert.Single((await OverviewAsync(_project)).Sections);

        Assert.Equal(new SectionProgress(_design, "Design", 11, 3, 3, 1, 3, 1, null), design);
        Assert.Equal((8, 11, false), (design.Open, design.PartsCount, design.IsFinished));
        await AssertPartsListTheirTasksAsync(_project, design);
    }

    [Fact]
    public async Task A_task_is_late_from_the_day_after_its_date_in_the_organisations_time_zone_on_its_row_in_its_section_the_filter_and_a_Status_update()
    {
        await _workspace.DisposeAsync();
        await FillAsync(await TestWorkspace.StartIsolatedAsync(postgres));
        await using (HasanaDbContext db = _workspace.OpenDatabase())
            await db.Organisations.ExecuteUpdateAsync(set => set.SetProperty(organisation => organisation.TimeZone, "Asia/Riyadh"), Ct);
        DateTimeOffset start = _workspace.Server.Clock.GetUtcNow();
        DateTimeOffset evening = new DateTimeOffset(start.Year, start.Month, start.Day, 20, 50, 0, TimeSpan.Zero).AddDays(1);
        _workspace.Server.Clock.Advance(evening - start);
        DateOnly day = DateOnly.FromDateTime(evening.UtcDateTime);
        long before = await DueAsync("Due the day before", day.AddDays(-1));
        long onDay = await DueAsync("Due on the day", day);
        await DueAsync("Due the day after", day.AddDays(1));
        await AddAsync(_design, ("Without a date", WorkStatus.ToDo));
        long closed = await DueAsync("Closed", day.AddDays(-1));
        await _workspace.SetStatusDirectlyAsync(closed, WorkStatus.Done);
        await _workspace.PauseAsync(await DueAsync("Paused", day.AddDays(-1)));

        await AssertLateAsync(before);
        _workspace.Server.Clock.Advance(TimeSpan.FromMinutes(20));
        await AssertLateAsync(before, onDay);
    }

    [Fact]
    public async Task The_progress_is_of_the_whole_section_whatever_the_filters_of_the_view_hide_and_the_same_for_every_reader()
    {
        await AddAsync(_design, ("Sketch", WorkStatus.Done));
        await AddAsync(_design, ("Ink", WorkStatus.ToDo));
        FilterGroup nothing = new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["Zebra"] }] };

        foreach (ViewLayout layout in new[] { ViewLayout.List, ViewLayout.Board, ViewLayout.Timeline })
        {
            ProjectDetail shown = await Projects(_omar).GetProjectAsync(new ProjectQuery { ProjectId = _project, Layout = layout, Filter = TaskFilter.Incomplete, Where = nothing }, Ct);

            Assert.Empty(shown.Sections.SelectMany(section => section.Tasks));
            SectionProgress design = Assert.Single(shown.Progress);
            Assert.Equal((2, 1, 1), (design.TaskCount, design.Completed, design.Open));
        }
    }

    [Fact]
    public async Task Milestones_count_and_subtasks_do_not_unless_the_project_lists_them_and_tasks_in_no_section_never_do()
    {
        long parent = await AddAsync(_design, ("Sketch", WorkStatus.ToDo));
        long milestone = await AddAsync(_design, ("Scope agreed", WorkStatus.ToDo));
        await _mona.Tasks.SetMilestoneAsync(new MilestoneForm { TaskId = milestone, IsMilestone = true }, Ct);
        await _mona.QuickAddAsync(_project, "Loose");
        await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Part" }, Ct);
        long listed = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Listed part" }, Ct);
        await using (HasanaDbContext db = _workspace.OpenDatabase())
        {
            db.TaskHomes.Add(new TaskHome { TaskId = listed, ProjectId = _project, SectionId = _design, Position = 9 });
            await db.SaveChangesAsync(Ct);
        }

        Assert.Equal(3, Assert.Single((await OverviewAsync(_project)).Sections).TaskCount);
    }

    [Fact]
    public async Task Sections_are_listed_in_the_order_of_the_project_with_an_empty_one_and_a_project_without_any_has_none()
    {
        long launch = await AddSectionAsync(_project, "Launch");
        await AddAsync(_design, ("Sketch", WorkStatus.Done));
        await Projects(_mona).MoveSectionAsync(new MoveSectionForm { OwnerId = _project, SectionId = launch, Places = -1 }, Ct);
        long bare = await _mona.CreateProjectAsync("Bare", _art);
        await _mona.QuickAddAsync(bare, "Loose");

        ProjectOverview overview = await OverviewAsync(_project);

        Assert.Equal([("Launch", 0, false), ("Design", 1, true)], overview.Sections.Select(section => (section.Name, section.TaskCount, section.IsFinished)));
        Assert.Empty((await OverviewAsync(bare)).Sections);
        Assert.Empty((await DetailAsync(_mona, bare)).Progress);
    }

    [Fact]
    public async Task A_Backlog_counts_only_what_it_completed_within_its_window_and_is_never_finished()
    {
        long backlog = await _mona.CreateBacklogAsync("Chores", _art);
        long crashes = await AddSectionAsync(backlog, "Crashes");
        await AddAsync((backlog, crashes), ("Long gone", WorkStatus.Done));
        _workspace.Server.Clock.Advance(TimeSpan.FromDays(20));

        SectionProgress quiet = Assert.Single((await OverviewAsync(backlog)).Sections);
        Assert.Equal(new SectionProgress(crashes, "Crashes", 1, 0, 0, 0, 0, 0, 14), quiet);
        Assert.False(quiet.IsFinished);

        await AddAsync((backlog, crashes), ("Fixed", WorkStatus.Done));
        await AddAsync((backlog, crashes), ("Dropped", WorkStatus.Rejected));
        await AddAsync((backlog, crashes), ("Open", WorkStatus.ToDo));

        SectionProgress busy = Assert.Single((await OverviewAsync(backlog)).Sections);
        Assert.Equal(new SectionProgress(crashes, "Crashes", 4, 2, 0, 0, 0, 1, 14), busy);
        Assert.Equal(busy, Assert.Single((await DetailAsync(_omar, backlog)).Progress));
        await AssertPartsListTheirTasksAsync(backlog, busy);
    }

    [Fact]
    public async Task Whoever_watches_the_project_hears_of_a_completed_a_moved_and_a_deleted_task()
    {
        long launch = await AddSectionAsync(_project, "Launch");
        long sketch = await AddAsync(_design, ("Sketch", WorkStatus.ToDo));
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await feed.WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        await signal.HearAsync(() => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = sketch, Status = WorkStatus.Done }, Ct));
        Assert.Equal([(1, 1), (0, 0)], await DoneAsync());

        await signal.HearAsync(() => _workspace.Server.Api<ITaskHomeService>(_mona.Browser).MoveTaskAsync(new MoveTaskForm { TaskId = sketch, ProjectId = _project, SectionId = launch }, Ct));
        Assert.Equal([(0, 0), (1, 1)], await DoneAsync());

        await signal.HearAsync(() => _workspace.Server.Api<IDeletionService>(_mona.Browser).DeleteTaskAsync(sketch, Ct));
        Assert.Equal([(0, 0), (0, 0)], await DoneAsync());
    }

    [Fact]
    public async Task Every_reader_folds_a_section_for_themselves_alone_and_finds_it_folded_on_another_device()
    {
        await FoldAsync(_omar, true);
        await FoldAsync(_omar, true);

        Assert.Equal([_design], (await DetailAsync(_omar, _project)).FoldedSectionIds);
        Assert.Empty((await DetailAsync(_mona, _project)).FoldedSectionIds);

        await FoldAsync(_omar, false);
        await FoldAsync(_omar, false);
        Assert.Empty((await DetailAsync(_omar, _project)).FoldedSectionIds);
    }

    [Fact]
    public async Task A_fold_reaches_the_persons_other_screens_once_it_changes_something()
    {
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _project), signal.SignalAsync);

        await signal.HearAsync(() => FoldAsync(_omar, true));
        await signal.HearAsync(() => FoldAsync(_omar, false));
    }

    [Fact]
    public async Task A_section_of_another_project_and_a_project_one_may_not_read_are_refused_and_a_removed_section_takes_its_folds_along()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        long hidden = await AddSectionAsync(secret, "Hidden");

        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => FoldAsync(_omar, new FoldSectionForm { ProjectId = secret, SectionId = hidden, IsFolded = true }));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownSection, () => FoldAsync(_omar, new FoldSectionForm { ProjectId = _project, SectionId = hidden, IsFolded = true }));

        await FoldAsync(_omar, true);
        await Projects(_mona).RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = _design }, Ct);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.False(await db.SectionFolds.AnyAsync(fold => fold.SectionId == _design, Ct));
    }

    private async Task FillAsync(TestWorkspace workspace)
    {
        _workspace = workspace;
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _design = await AddSectionAsync(_project, "Design");
    }

    /// <summary>Asserts that exactly the tasks with <paramref name="ids" /> are late wherever the project shows it.</summary>
    private async Task AssertLateAsync(params long[] ids)
    {
        ProjectDetail shown = await Projects(_mona).GetProjectAsync(new ProjectQuery { ProjectId = _project, Filter = TaskFilter.All }, Ct);

        Assert.Equal(ids, shown.Sections.SelectMany(section => section.Tasks).Where(task => task.IsLate).Select(task => task.Id).Order());
        Assert.Equal(ids.Length, Assert.Single(shown.Progress).Late);
        Assert.Equal(ids, (await ListedAsync(_project, (TaskFilter.All, ReadyFilters.Of(ReadyFilter.Late)))).Order());
        Assert.Equal(ids.Length, (await _workspace.Server.Api<IStatusUpdateService>(_mona.Browser).GetProgressAsync(_project, Ct)).LateTaskCount);
    }

    private async Task<long> DueAsync(string name, DateOnly due)
    {
        long id = await AddAsync(_design, (name, WorkStatus.ToDo));
        await SetDueAsync(id, due);
        return id;
    }

    /// <summary>Asserts that the filter of each part lists as many tasks as the part counts, that they are all different, and that the section's own filter lists it whole.</summary>
    private async Task AssertPartsListTheirTasksAsync(long projectId, SectionProgress section)
    {
        List<long> listed = [];
        foreach (SectionPart part in Enum.GetValues<SectionPart>())
        {
            List<long> ids = await ListedAsync(projectId, (section.ShowOf(part), section.FilterOf(part)));
            Assert.Equal((part, section.CountOf(part)), (part, ids.Count));
            listed.AddRange(ids);
        }

        Assert.Equal(section.PartsCount, listed.Distinct().Count());
        Assert.Equal(section.TaskCount, (await ListedAsync(projectId, (TaskFilter.All, section.Filter()))).Count);
    }

    private async Task<List<long>> ListedAsync(long projectId, (TaskFilter Show, FilterGroup Filter) link)
    {
        FilterGroup fromAddress = FilterAddress.Read(FilterAddress.Write(link.Filter))!;
        ProjectDetail detail = await Projects(_mona).GetProjectAsync(new ProjectQuery { ProjectId = projectId, Filter = link.Show, Where = fromAddress }, Ct);
        return detail.Sections.SelectMany(view => view.Tasks).Select(task => task.Id).ToList();
    }

    private async Task<List<(int Completed, int Count)>> DoneAsync() => (await OverviewAsync(_project)).Sections.Select(section => (section.Completed, section.TaskCount)).ToList();

    private Task<long> AddAsync(long sectionId, (string Name, WorkStatus Status) task) => AddAsync((_project, sectionId), task);

    /// <summary>Adds a task to a section and puts it in a status, closing it now when the status does.</summary>
    private async Task<long> AddAsync((long ProjectId, long SectionId) place, (string Name, WorkStatus Status) task)
    {
        long id = await _mona.QuickAddAsync(new QuickAddForm { ProjectId = place.ProjectId, SectionId = place.SectionId, Name = task.Name });
        if (task.Status != WorkStatus.ToDo)
            await _workspace.SetStatusDirectlyAsync(id, task.Status);

        return id;
    }

    private Task LateAsync(long taskId) => SetDueAsync(taskId, DateOnly.FromDateTime(_workspace.Server.Clock.GetUtcNow().UtcDateTime).AddDays(-7));

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }

    private Task<long> AddSectionAsync(long projectId, string name) => Projects(_mona).AddSectionAsync(new NewSectionForm { ProjectId = projectId, Name = name }, Ct);

    private Task FoldAsync(TestWorkspace.Member member, bool isFolded) => FoldAsync(member, new FoldSectionForm { ProjectId = _project, SectionId = _design, IsFolded = isFolded });

    private Task FoldAsync(TestWorkspace.Member member, FoldSectionForm form) => Projects(member).FoldSectionAsync(form, Ct);

    private Task<ProjectDetail> DetailAsync(TestWorkspace.Member member, long projectId) => Projects(member).GetProjectAsync(new ProjectQuery { ProjectId = projectId }, Ct);

    private Task<ProjectOverview> OverviewAsync(long projectId) => _workspace.Server.Api<IProjectOverviewService>(_omar.Browser).GetOverviewAsync(projectId, Ct);

    private IProjectService Projects(TestWorkspace.Member member) => _workspace.Server.Api<IProjectService>(member.Browser);
}
