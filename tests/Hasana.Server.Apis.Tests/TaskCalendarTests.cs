using Hasana.Application.Decisions;
using Hasana.Application.Deletion;
using Hasana.Application.Filtering;
using Hasana.Application.LiveUpdates;
using Hasana.Application.MyWork;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;
using Hasana.Application.TaskCalendars;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class TaskCalendarTests(PostgresContainer postgres) : ArtTeamCalendarTestsBase(postgres)
{
    private static readonly DateOnly TUESDAY = new(2026, 12, 15);
    private static readonly DateOnly MONTH_START = new(2026, 11, 29);
    private static readonly DateOnly MONTH_END = new(2027, 1, 2);

    [Fact]
    public async Task A_team_calendar_shows_the_tasks_of_the_team_and_those_below_in_any_project_the_reader_may_read_to_anyone()
    {
        long own = await AddOwnAsync("Sketch", THURSDAY);
        long engineering = await Cast.Workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member engineer = await Cast.Workspace.AddPersonToAsync("Huda Karim", (engineering, TeamRole.Lead));
        long engine = await engineer.CreateProjectAsync("Engine", engineering);
        long sent = await engineer.QuickAddAsync(engine, "Icons");
        await SetDatesAsync(engineer, new Span(sent, null, TUESDAY));
        await engineer.AssignTeamAsync(sent, Cast.ArtId);
        long secretProject = await Cast.Mona.CreateProjectAsync("Secret", (Cast.ArtId, ItemVisibility.Private));
        long secret = await Cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = secretProject, Name = "Hidden", OwnDueDate = TUESDAY });
        long undated = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Some day");

        IReadOnlyList<CalendarTaskView> studio = await OfTeamAsync(Cast.Mona, Cast.StudioId);

        Assert.Equal([sent, secret, own, undated], studio.Select(shown => shown.Task.Id));
        Assert.Equal(["Engine", "Secret", "Spring release", "Spring release"], studio.Select(shown => shown.ProjectName));
        Assert.True(studio[0].Task.IsInIntake);
        Assert.Equal([sent, own, undated], (await OfTeamAsync(Cast.Omar, Cast.ArtId)).Select(shown => shown.Task.Id));
        Assert.Empty(await OfTeamAsync(Cast.Mona, engineering));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => OfTeamAsync(Cast.Mona, TestWorkspace.UNKNOWN_ID));
    }

    [Fact]
    public async Task A_calendar_reads_the_tasks_whose_dates_touch_its_days_and_the_open_ones_with_no_date()
    {
        long before = await AddOwnAsync("Before", MONTH_START.AddDays(-1));
        long into = await AddOwnAsync("Into", MONTH_START);
        long outOf = await AddOwnAsync("Out of", MONTH_END.AddDays(5));
        await SetDatesAsync(Cast.Mona, new Span(outOf, MONTH_END, MONTH_END.AddDays(5)));
        long after = await AddOwnAsync("After", MONTH_END.AddDays(1));
        long done = await AddOwnAsync("Done", TUESDAY);
        long doneUndated = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Done some day");
        long undated = await Cast.Mona.QuickAddOwnAsync(Cast.ProjectId, "Some day");
        foreach (long closed in new[] { done, doneUndated })
            await Cast.Workspace.SetStatusDirectlyAsync(closed, WorkStatus.Done);

        HashSet<long> all = (await OfTeamAsync(Cast.Mona, Cast.ArtId)).Select(shown => shown.Task.Id).ToHashSet();
        HashSet<long> mine = (await MineAsync(Cast.Mona)).Tasks.Select(shown => shown.Task.Id).ToHashSet();
        HashSet<long> open = (await Calendars(Cast.Mona).GetMineAsync(new CalendarQuery { From = MONTH_START, To = MONTH_END, IsOpenOnly = true }, Ct)).Tasks.Select(shown => shown.Task.Id).ToHashSet();

        Assert.Equal([into, outOf, done, undated], all);
        Assert.Equal(all, mine);
        Assert.Equal([into, outOf, undated], open);
        Assert.DoesNotContain(before, all);
        Assert.DoesNotContain(after, all);
    }

    [Fact]
    public async Task A_task_says_what_the_reader_may_do_to_its_dates_its_parent_and_whether_its_dates_break_a_dependency()
    {
        long parent = await AddOwnAsync("Walk cycle", THURSDAY);
        long subtask = await Cast.Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = parent, Name = "Keys" }, Ct);
        await Cast.Mona.AssignAsync(subtask, Cast.Mona.Id);
        long blocking = await AddOwnAsync("Rig", THURSDAY);
        await Cast.Workspace.Server.Api<IDependencyService>(Cast.Mona.Browser)
            .SetDependencyAsync(new DependencyForm { TaskId = subtask, OtherTaskId = blocking, Direction = DependencyDirection.BlockedBy }, Ct);
        await SetDatesAsync(Cast.Mona, new Span(subtask, null, TUESDAY));

        CalendarTaskView own = (await OfTeamAsync(Cast.Mona, Cast.ArtId)).Single(shown => shown.Task.Id == subtask);
        CalendarTaskView read = (await OfTeamAsync(Cast.Omar, Cast.ArtId)).Single(shown => shown.Task.Id == subtask);

        Assert.Equal(("Walk cycle", true, true, false), (own.ParentName, own.CanChange, own.DateRights!.CanChange, own.DateRights.IsOfAnotherProject));
        Assert.Equal((false, false), (read.CanChange, read.DateRights!.CanChange));
        Assert.True(own.IsInConflict);
        Assert.False((await OfTeamAsync(Cast.Mona, Cast.ArtId)).Single(shown => shown.Task.Id == blocking).IsInConflict);
    }

    [Fact]
    public async Task The_callers_calendar_has_their_tasks_and_the_reviews_and_decisions_they_owe_each_on_its_own_date()
    {
        long mine = await Cast.Sami.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = "Budget", OwnDueDate = THURSDAY });
        long reviewed = await AddOwnAsync("Poster", THURSDAY.AddDays(7));
        await Cast.Mona.Reviews.RequestApprovalAsync(new RequestApprovalForm
        {
            TaskId = reviewed,
            Deliverables =
            [
                new DeliverableForm { Name = "Art", ReviewerIds = [Cast.Sami.Id], DueDate = TUESDAY },
                new DeliverableForm { Name = "Copy", ReviewerIds = [Cast.Sami.Id], DueDate = TUESDAY },
            ],
        }, Ct);
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = reviewed, Question = "Which red?", DeciderId = Cast.Sami.Id, AnswerBy = THURSDAY }, Ct);
        await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = reviewed, Question = "Which font?", DeciderId = Cast.Sami.Id, AnswerBy = MONTH_END.AddDays(3) }, Ct);

        MyCalendar calendar = await MineAsync(Cast.Sami);

        Assert.Equal([mine], calendar.Tasks.Select(shown => shown.Task.Id));
        Assert.Equal([(reviewed, OwedKind.Review, 2, TUESDAY), (reviewed, OwedKind.Decision, 1, THURSDAY)],
            calendar.Owed.Select(owed => (owed.OnTask.Task.Id, owed.Owed.Kind, owed.Owed.Count, owed.Owed.DueDate!.Value)));
        Assert.Equal("Spring release", calendar.Owed[0].OnTask.ProjectName);
        Assert.Empty((await MineAsync(Cast.Mona)).Owed);
    }

    [Fact]
    public async Task The_callers_tasks_come_in_the_order_they_keep_them()
    {
        long first = await AddOwnAsync("First", TUESDAY);
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long second = await AddOwnAsync("Second", TUESDAY);
        Cast.Workspace.Server.Clock.Advance(TimeSpan.FromMinutes(1));
        long third = await AddOwnAsync("Third", TUESDAY);
        await Cast.Workspace.Server.Api<IMyWorkService>(Cast.Mona.Browser).MoveAsync(new MoveMyTaskForm { TaskId = first, BeforeTaskId = second }, Ct);

        Assert.Equal([third, first, second], (await MineAsync(Cast.Mona)).Tasks.Select(shown => shown.Task.Id));
    }

    [Fact]
    public async Task The_filter_narrows_the_tasks_and_what_is_owed_together()
    {
        long poster = await AddOwnAsync("Poster", THURSDAY);
        long banner = await AddOwnAsync("Banner", THURSDAY);
        foreach (long task in new[] { poster, banner })
            await Cast.Mona.DecisionRequests.AskAsync(new DecisionRequestForm { TaskId = task, Question = "Which red?", DeciderId = Cast.Sami.Id, AnswerBy = TUESDAY }, Ct);

        await Cast.Mona.AssignAsync(poster, Cast.Dina.Id);
        CalendarQuery query = new()
        {
            From = MONTH_START,
            To = MONTH_END,
            Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [$"{Cast.Dina.Id}"] }] },
        };

        Assert.Equal([poster, banner], (await MineAsync(Cast.Sami)).Owed.Select(owed => owed.OnTask.Task.Id));
        Assert.Equal([poster], (await Calendars(Cast.Sami).GetMineAsync(query, Ct)).Owed.Select(owed => owed.OnTask.Task.Id));
        Assert.Empty((await Calendars(Cast.Mona).GetMineAsync(query, Ct)).Tasks);
        Assert.Equal([poster], (await Calendars(Cast.Mona).GetOfTeamAsync(Cast.ArtId, query, Ct)).Select(shown => shown.Task.Id));
    }

    [Fact]
    public async Task Only_projects_where_the_caller_may_assign_themselves_take_a_task_of_their_own()
    {
        long archived = await Cast.Mona.CreateProjectAsync("Archived", Cast.ArtId);
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);
        long autumn = await Cast.Mona.CreateProjectAsync("Autumn release", Cast.ArtId);
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.ArtId, TeamRole.Guest));

        Assert.Equal([new ProjectChoice(autumn, "Autumn release"), new ProjectChoice(Cast.ProjectId, "Spring release")], await TakingOwnAsync(Cast.Mona));
        foreach (TestWorkspace.Member other in new[] { Cast.Lina, Cast.Omar, guest })
            Assert.Empty(await TakingOwnAsync(other));

        await Cast.Workspace.MakeLeadOnlyAsync(Cast.ArtId);

        Assert.Empty(await TakingOwnAsync(Cast.Mona));
        Assert.Equal(2, (await TakingOwnAsync(Cast.Dina)).Count);
    }

    [Fact]
    public async Task Whoever_works_on_a_teams_projects_is_told_of_those_in_use_alone()
    {
        long archived = await Cast.Mona.CreateProjectAsync("Archived", Cast.ArtId);
        await Cast.Mona.Projects.SetArchivedAsync(new ProjectArchiveForm { ProjectId = archived, IsArchived = true }, Ct);
        TestWorkspace.Member guest = await Cast.Workspace.AddPersonToAsync("Huda Karim", (Cast.ArtId, TeamRole.Guest));

        foreach (TestWorkspace.Member worker in new[] { Cast.Mona, Cast.Lina, Cast.Dina })
            Assert.Equal([Cast.ProjectId], (await worker.Projects.GetWorkedProjectsAsync(Ct)).Select(project => project.Id));
        foreach (TestWorkspace.Member other in new[] { Cast.Omar, guest })
            Assert.Empty(await other.Projects.GetWorkedProjectsAsync(Ct));
    }

    [Fact]
    public async Task Only_a_lead_or_Dispatcher_creates_a_task_on_a_day_where_none_may_be_their_own()
    {
        NewTaskForm form = new() { Name = "Ink the hero", ProjectId = Cast.ProjectId, DueDate = THURSDAY, IsForTeam = true };
        await Cast.Workspace.MakeLeadOnlyAsync(Cast.ArtId);
        Assert.Empty(await TakingOwnAsync(Cast.Lina));

        long created = await Cast.Lina.Tasks.CreateTaskAsync(form, Ct);

        Assert.Equal(THURSDAY, (await Cast.Lina.Tasks.GetTaskAsync(created, Ct)).DueDate);
        Assert.Contains(created, (await OfTeamAsync(Cast.Lina, Cast.ArtId)).Select(shown => shown.Task.Id));
        await TestWorkspace.AssertRefusedAsync(Refusal.DueDateNotAllowed, () => Cast.Mona.Tasks.CreateTaskAsync(form, Ct));
    }

    [Fact]
    public async Task A_team_calendars_views_and_default_are_saved_by_its_lead_and_Dispatchers_and_those_above_and_shared()
    {
        SavedViewTarget page = new() { Page = SavedViewPage.TeamCalendar, TeamId = Cast.ArtId };
        SavedViewSettings week = new() { CalendarSpan = CalendarSpan.Week, CompletionFilter = TaskFilter.Incomplete, Sort = TaskSort.DueDate };

        foreach (TestWorkspace.Member saver in new[] { Cast.Lina, Cast.Sami, Cast.Dina })
            await Views(saver).CreateViewAsync(new NewViewForm { Target = page, Name = $"Week of {saver.Id}", Settings = week }, Ct);

        foreach (TestWorkspace.Member other in new[] { Cast.Mona, Cast.Omar })
        {
            await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(other).CreateViewAsync(new NewViewForm { Target = page, Name = "Mine", Settings = week }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(other).SaveDefaultAsync(new SaveDefaultForm { Target = page, Settings = week }, Ct));
        }

        await Views(Cast.Dina).SaveDefaultAsync(new SaveDefaultForm { Target = page, Settings = week }, Ct);

        SavedViewSettings opened = (await Views(Cast.Omar).GetDefaultAsync(page, Ct)).View!.Settings;
        Assert.Equal((CalendarSpan.Week, TaskFilter.Incomplete, TaskSort.Position), (opened.CalendarSpan, opened.CompletionFilter, opened.Sort));
        Assert.Equal(4, (await Views(Cast.Omar).GetViewsAsync(page, Ct)).Views.Count);
        Assert.Empty((await Views(Cast.Omar).GetViewsAsync(new SavedViewTarget { Page = SavedViewPage.Intake, TeamId = Cast.ArtId }, Ct)).Views);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Views(Cast.Mona).GetViewsAsync(new SavedViewTarget { Page = SavedViewPage.TeamCalendar, TeamId = TestWorkspace.UNKNOWN_ID }, Ct));
    }

    [Fact]
    public async Task A_personal_view_of_My_Tasks_holds_its_calendar_with_a_month_or_week_and_which_tasks_it_shows()
    {
        SavedViewTarget page = new() { Page = SavedViewPage.MyTasks };
        SavedViewSettings week = new() { Layout = ViewLayout.Calendar, CalendarSpan = CalendarSpan.Week, CompletionFilter = TaskFilter.All };
        long calendar = await Views(Cast.Mona).CreateViewAsync(new NewViewForm { Target = page, Name = "Week", Settings = week }, Ct);
        week.Layout = ViewLayout.List;
        long list = await Views(Cast.Mona).CreateViewAsync(new NewViewForm { Target = page, Name = "List", Settings = week }, Ct);

        SavedViewSettings kept = (await Views(Cast.Mona).GetViewAsync(new ViewReference { Target = page, ViewId = calendar }, Ct)).View!.Settings;
        SavedViewSettings plain = (await Views(Cast.Mona).GetViewAsync(new ViewReference { Target = page, ViewId = list }, Ct)).View!.Settings;

        Assert.Equal((ViewLayout.Calendar, CalendarSpan.Week, TaskFilter.All), (kept.Layout, kept.CalendarSpan, kept.CompletionFilter));
        Assert.Equal((ViewLayout.List, null, null), (plain.Layout, plain.CalendarSpan, plain.CompletionFilter));
    }

    [Fact]
    public async Task A_watched_team_calendar_hears_of_its_tasks_and_those_of_teams_below_as_they_come_move_leave_and_are_deleted()
    {
        long task = await AddOwnAsync("Sketch", THURSDAY);
        long elsewhere = await Cast.Workspace.CreateTeamAsync("Elsewhere");
        ChangeSignal signal = new();
        await using IAsyncDisposable watch = await Cast.Workspace.Server.ChangeFeed(Cast.Omar.Browser).WatchAsync(new LiveItem(LiveItemKind.TeamCalendar, Cast.StudioId), signal.SignalAsync);

        await signal.HearAsync(() => AddOwnAsync("Another", THURSDAY));
        await signal.HearAsync(() => SetDatesAsync(Cast.Mona, new Span(task, null, TUESDAY)));
        await signal.HearAsync(() => Cast.Mona.HandOffAsync(task, elsewhere));
        long gone = await AddOwnAsync("Gone", THURSDAY);
        await signal.HearAsync(() => Cast.Workspace.Server.Api<IDeletionService>(Cast.Mona.Browser).DeleteTaskAsync(gone, Ct));
        await signal.HearAsync(() => Views(Cast.Lina).SaveDefaultAsync(new SaveDefaultForm { Target = new SavedViewTarget { Page = SavedViewPage.TeamCalendar, TeamId = Cast.StudioId }, Settings = new SavedViewSettings() }, Ct));
    }

    private Task<long> AddOwnAsync(string name, DateOnly dueDate) => Cast.Mona.QuickAddAsync(new QuickAddForm { ProjectId = Cast.ProjectId, Name = name, OwnDueDate = dueDate });

    private static Task SetDatesAsync(TestWorkspace.Member member, Span span) =>
        member.Dates.ChangeDatesAsync(new ChangeDatesForm { TaskId = span.TaskId, Due = new DateUpdate(span.DueDate), Start = span.StartDate is { } start ? new DateUpdate(start) : null }, Ct);

    private Task<IReadOnlyList<ProjectChoice>> TakingOwnAsync(TestWorkspace.Member member) => Calendars(member).GetProjectsTakingOwnAsync(Ct);

    private Task<IReadOnlyList<CalendarTaskView>> OfTeamAsync(TestWorkspace.Member reader, long teamId) =>
        Calendars(reader).GetOfTeamAsync(teamId, new CalendarQuery { From = MONTH_START, To = MONTH_END }, Ct);

    private Task<MyCalendar> MineAsync(TestWorkspace.Member reader) => Calendars(reader).GetMineAsync(new CalendarQuery { From = MONTH_START, To = MONTH_END }, Ct);

    private ITaskCalendarService Calendars(TestWorkspace.Member member) => Cast.Workspace.Server.Api<ITaskCalendarService>(member.Browser);

    private ISavedViewService Views(TestWorkspace.Member member) => Cast.Workspace.Server.Api<ISavedViewService>(member.Browser);

    /// <summary>The dates to give a task.</summary>
    private readonly record struct Span(long TaskId, DateOnly? StartDate, DateOnly DueDate);
}
