using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class NamedViewTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _reader = null!;
    private TestWorkspace.Member _outsider = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        ArtCast cast = await ArtCast.StartAsync(await TestWorkspace.StartAloneAsync(postgres));
        (_workspace, _art, _mona) = (cast.Workspace, cast.ArtId, cast.Mona);
        long audio = await _workspace.CreateTeamAsync("Audio");
        _reader = await _workspace.AddPersonToAsync("Sara Nasser", (audio, TeamRole.Member));
        _outsider = await _workspace.AddPersonToAsync("Omar Aziz", (audio, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", (_art, ItemVisibility.Public));
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_may_save_the_default_makes_renames_changes_and_deletes_shared_views_that_every_reader_sees()
    {
        FilterGroup where = new() { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] };
        long board = await Views(_mona).CreateViewAsync(On(Project(_project), New("Board of mine", Of(ViewLayout.Board, where))), Ct);

        await Views(_mona).RenameViewAsync(new RenameViewForm { Target = Project(_project), ViewId = board, Name = "  Mine on the board " }, Ct);
        await Views(_mona).ChangeViewAsync(new ChangeViewForm { Target = Project(_project), ViewId = board, Settings = new SavedViewSettings { Layout = ViewLayout.List, Sort = TaskSort.DueDate } }, Ct);

        SavedViewSummary seen = (await Views(_reader).GetViewAsync(Ref(Project(_project), board), Ct)).View!;
        Assert.Equal(("Mine on the board", ViewLayout.List, TaskSort.DueDate, false), (seen.Name, seen.Settings.Layout, seen.Settings.Sort, seen.IsDefault));
        Assert.Null(seen.Settings.Where);
        PageViews listed = await Views(_reader).GetViewsAsync(Project(_project), Ct);
        Assert.False(listed.CanSave);
        Assert.Equal(["Mine on the board"], listed.Views.Select(view => view.Name).ToArray());

        await Views(_mona).DeleteViewAsync(Ref(Project(_project), board), Ct);

        Assert.Null((await Views(_reader).GetViewAsync(Ref(Project(_project), board), Ct)).View);
        Assert.Empty((await Views(_reader).GetViewsAsync(Project(_project), Ct)).Views);
    }

    [Fact]
    public async Task Someone_who_may_not_save_the_default_cannot_manage_views_and_an_unreadable_page_does_not_exist()
    {
        long board = await Views(_mona).CreateViewAsync(On(Project(_project), New("Board", Of(ViewLayout.Board))), Ct);
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(_reader).CreateViewAsync(On(Project(_project), New("Mine", Of(ViewLayout.List))), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(_reader).RenameViewAsync(new RenameViewForm { Target = Project(_project), ViewId = board, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(_reader).DeleteViewAsync(Ref(Project(_project), board), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(_reader).SetDefaultViewAsync(Ref(Project(_project), board), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Views(_outsider).GetViewsAsync(Project(secret), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Views(_outsider).GetViewAsync(Ref(Project(secret), 1), Ct));
        Assert.Single((await Views(_mona).GetViewsAsync(Project(_project), Ct)).Views);
    }

    [Fact]
    public async Task A_view_name_is_unique_on_its_page_whatever_its_case_and_another_page_may_reuse_it()
    {
        long other = await _mona.CreateProjectAsync("Autumn release", (_art, ItemVisibility.Public));
        long board = await Views(_mona).CreateViewAsync(On(Project(_project), New("Board", Of(ViewLayout.Board))), Ct);
        long list = await Views(_mona).CreateViewAsync(On(Project(_project), New("List", Of(ViewLayout.List))), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.ViewNameTaken, () => Views(_mona).CreateViewAsync(On(Project(_project), New(" BOARD ", Of(ViewLayout.List))), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ViewNameTaken, () => Views(_mona).RenameViewAsync(new RenameViewForm { Target = Project(_project), ViewId = list, Name = "board" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidViewName, () => Views(_mona).CreateViewAsync(On(Project(_project), New("   ", Of(ViewLayout.List))), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidViewName, () => Views(_mona).CreateViewAsync(On(Project(_project), New(new string('x', SavedView.MAX_NAME_LENGTH + 1), Of(ViewLayout.List))), Ct));
        await Views(_mona).RenameViewAsync(new RenameViewForm { Target = Project(_project), ViewId = board, Name = "BOARD" }, Ct);
        await Views(_mona).CreateViewAsync(On(Project(other), New("Board", Of(ViewLayout.Board))), Ct);
    }

    [Fact]
    public async Task Two_views_made_at_once_under_one_name_leave_one()
    {
        Task<long>[] makes = [.. Enumerable.Range(0, 4).Select(_ => Views(_mona).CreateViewAsync(On(Project(_project), New("Same", Of(ViewLayout.List))), Ct))];

        try
        {
            await Task.WhenAll(makes);
        }
        catch (RefusedException)
        {
        }

        await Task.WhenAll(makes.Select(make => Task.WhenAny(make)));

        Assert.Equal(1, makes.Count(make => make.IsCompletedSuccessfully));
        Assert.Single((await Views(_mona).GetViewsAsync(Project(_project), Ct)).Views);
    }

    [Fact]
    public async Task The_menu_lists_the_default_first_then_the_rest_by_name_and_marking_another_default_keeps_the_old_one_as_a_view()
    {
        long zebra = await Views(_mona).CreateViewAsync(On(Project(_project), New("Zebra", Of(ViewLayout.List))), Ct);
        await Views(_mona).CreateViewAsync(On(Project(_project), New("apple", Of(ViewLayout.List))), Ct);
        long mango = await Views(_mona).CreateViewAsync(On(Project(_project), New("Mango", Of(ViewLayout.Board))), Ct);

        await Views(_mona).SetDefaultViewAsync(Ref(Project(_project), zebra), Ct);
        await Views(_mona).SetDefaultViewAsync(Ref(Project(_project), mango), Ct);

        PageViews views = await Views(_reader).GetViewsAsync(Project(_project), Ct);
        Assert.Equal(["Mango", "apple", "Zebra"], views.Views.Select(view => view.Name).ToArray());
        Assert.Equal([true, false, false], views.Views.Select(view => view.IsDefault).ToArray());
        PageDefault page = await Views(_reader).GetDefaultAsync(Project(_project), Ct);
        Assert.Equal(("Mango", ViewLayout.Board), (page.View!.Name, page.View.Settings.Layout));
    }

    [Fact]
    public async Task A_project_opens_on_its_Timeline_when_a_view_that_holds_it_is_the_default()
    {
        FilterGroup where = ReadyFilters.Of(ReadyFilter.Late);
        long timeline = await Views(_mona).CreateViewAsync(On(Project(_project), New("Late on the Timeline", Of(ViewLayout.Timeline, where))), Ct);

        await Views(_mona).SetDefaultViewAsync(Ref(Project(_project), timeline), Ct);

        SavedViewSettings opened = (await Views(_reader).GetDefaultAsync(Project(_project), Ct)).View!.Settings;
        Assert.Equal((ViewLayout.Timeline, where.Conditions.Count), (opened.Layout, opened.Where!.Conditions.Count));
    }

    [Fact]
    public async Task A_view_and_the_default_keep_Calendar_with_a_month_or_a_week_which_no_other_layout_holds()
    {
        long week = await Views(_mona).CreateViewAsync(On(Project(_project), New("This week", new SavedViewSettings { Layout = ViewLayout.Calendar, CalendarSpan = CalendarSpan.Week })), Ct);
        long month = await Views(_mona).CreateViewAsync(On(Project(_project), New("This month", Of(ViewLayout.Calendar))), Ct);
        long board = await Views(_mona).CreateViewAsync(On(Project(_project), New("Board", new SavedViewSettings { Layout = ViewLayout.Board, CalendarSpan = CalendarSpan.Week })), Ct);
        await Views(_mona).SetDefaultViewAsync(Ref(Project(_project), week), Ct);

        SavedViewSettings opened = (await Views(_reader).GetDefaultAsync(Project(_project), Ct)).View!.Settings;
        Assert.Equal((ViewLayout.Calendar, CalendarSpan.Week), (opened.Layout, opened.CalendarSpan));
        Assert.Equal(CalendarSpan.Month, (await Views(_reader).GetViewAsync(Ref(Project(_project), month), Ct)).View!.Settings.CalendarSpan);
        Assert.Null((await Views(_reader).GetViewAsync(Ref(Project(_project), board), Ct)).View!.Settings.CalendarSpan);

        SavedViewSettings unknown = new() { Layout = ViewLayout.Calendar, CalendarSpan = (CalendarSpan)99 };
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedViewSettings, () => Views(_mona).ChangeViewAsync(new ChangeViewForm { Target = Project(_project), ViewId = week, Settings = unknown }, Ct));
    }

    [Fact]
    public async Task Saving_the_default_leaves_a_default_that_a_person_named_as_it_was_and_makes_a_new_one()
    {
        long mine = await Views(_mona).CreateViewAsync(On(Project(_project), New("Mine", Of(ViewLayout.Board))), Ct);
        await Views(_mona).SetDefaultViewAsync(Ref(Project(_project), mine), Ct);

        await Views(_mona).SaveDefaultAsync(new SaveDefaultForm { Target = Project(_project), Settings = Of(ViewLayout.List) }, Ct);
        await Views(_mona).SaveDefaultAsync(new SaveDefaultForm { Target = Project(_project), Settings = Of(ViewLayout.Calendar) }, Ct);

        PageViews views = await Views(_reader).GetViewsAsync(Project(_project), Ct);
        Assert.Equal([("Default", true), ("Mine", false)], views.Views.Select(view => (view.Name, view.IsDefault)));
        Assert.Equal(ViewLayout.Calendar, (await Views(_reader).GetDefaultAsync(Project(_project), Ct)).View!.Settings.Layout);
        Assert.Equal(ViewLayout.Board, (await Views(_reader).GetViewAsync(Ref(Project(_project), mine), Ct)).View!.Settings.Layout);
    }

    [Fact]
    public async Task Two_saves_of_the_default_at_once_over_a_named_one_leave_one_new_default()
    {
        long mine = await Views(_mona).CreateViewAsync(On(Project(_project), New("Mine", Of(ViewLayout.Board))), Ct);
        await Views(_mona).SetDefaultViewAsync(Ref(Project(_project), mine), Ct);

        await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Views(_mona).SaveDefaultAsync(new SaveDefaultForm { Target = Project(_project), Settings = Of(ViewLayout.List) }, Ct)));

        PageViews views = await Views(_reader).GetViewsAsync(Project(_project), Ct);
        Assert.Equal([("Default", true), ("Mine", false)], views.Views.Select(view => (view.Name, view.IsDefault)));
    }

    [Fact]
    public async Task Deleting_the_default_leaves_the_page_without_one_and_saving_a_default_again_avoids_a_taken_name()
    {
        await Views(_mona).SaveDefaultAsync(new SaveDefaultForm { Target = Project(_project), Settings = new SavedViewSettings { Layout = ViewLayout.Board } }, Ct);
        long first = (await Views(_mona).GetDefaultAsync(Project(_project), Ct)).View!.Id;
        long taken = await Views(_mona).CreateViewAsync(On(Project(_project), New("Default 2", Of(ViewLayout.List))), Ct);

        await Views(_mona).DeleteViewAsync(Ref(Project(_project), first), Ct);
        await Views(_mona).CreateViewAsync(On(Project(_project), New("Default", Of(ViewLayout.List))), Ct);

        Assert.Null((await Views(_reader).GetDefaultAsync(Project(_project), Ct)).View);
        await Views(_mona).SaveDefaultAsync(new SaveDefaultForm { Target = Project(_project), Settings = new SavedViewSettings { Layout = ViewLayout.Board } }, Ct);
        PageViews views = await Views(_reader).GetViewsAsync(Project(_project), Ct);
        Assert.Equal(["Default 3", "Default", "Default 2"], views.Views.Select(view => view.Name).ToArray());
        Assert.Equal(taken, views.Views.Single(view => view.Name == "Default 2").Id);
    }

    [Fact]
    public async Task A_view_of_another_page_is_not_found_and_conditions_naming_gone_things_come_back_unavailable()
    {
        long other = await _mona.CreateProjectAsync("Autumn release", (_art, ItemVisibility.Public));
        long board = await Views(_mona).CreateViewAsync(On(Project(other), New("Board", Of(ViewLayout.Board))), Ct);
        FilterGroup gone = new() { Conditions = [new FilterCondition { Field = FilterField.Tag, Operator = FilterOperator.Is, Values = [long.MaxValue.ToString()] }] };
        long gonePerson = await Views(_mona).CreateViewAsync(On(Project(_project), New("Gone", Of(ViewLayout.List, gone))), Ct);

        Assert.Null((await Views(_mona).GetViewAsync(Ref(Project(_project), board), Ct)).View);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(_mona).DeleteViewAsync(Ref(Project(_project), board), Ct));
        Assert.True((await Views(_mona).GetViewAsync(Ref(Project(_project), gonePerson), Ct)).View!.Settings.Where!.Conditions.Single().IsUnavailable);
    }

    [Fact]
    public async Task Intake_views_are_made_by_those_who_triage_and_the_Inbox_has_none()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));

        long id = await Views(lead).CreateViewAsync(On(Intake(_art), New("Oldest", Of(ViewLayout.List))), Ct);

        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(_mona).CreateViewAsync(On(Intake(_art), New("Mine", Of(ViewLayout.List))), Ct));
        Assert.Equal(["Oldest"], (await Views(_mona).GetViewsAsync(Intake(_art), Ct)).Views.Select(view => view.Name).ToArray());
        Assert.NotNull((await Views(_mona).GetViewAsync(Ref(Intake(_art), id), Ct)).View);
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedViewTarget, () => Views(_mona).GetViewsAsync(new SavedViewTarget { Page = SavedViewPage.Inbox }, Ct));
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(1, await db.SavedViews.CountAsync(Ct));
    }

    [Fact]
    public async Task A_member_makes_renames_changes_marks_default_and_deletes_their_own_My_Tasks_views()
    {
        long board = await Views(_reader).CreateViewAsync(On(MyTasks(), New("Board", Of(ViewLayout.Board, ReadyFilters.Of(ReadyFilter.Late)))), Ct);
        await Views(_reader).CreateViewAsync(On(MyTasks(), New("Apart", Of(ViewLayout.List))), Ct);

        await Views(_reader).RenameViewAsync(new RenameViewForm { Target = MyTasks(), ViewId = board, Name = "Late board" }, Ct);
        await Views(_reader).SetDefaultViewAsync(Ref(MyTasks(), board), Ct);

        Assert.Equal(["Late board", "Apart"], (await Views(_reader).GetViewsAsync(MyTasks(), Ct)).Views.Select(view => view.Name).ToArray());
        PageDefault page = await Views(_reader).GetDefaultAsync(MyTasks(), Ct);
        Assert.Equal(("Late board", ViewLayout.Board), (page.View!.Name, page.View.Settings.Layout));
        Assert.NotNull(page.View.Settings.Where);

        await Views(_reader).ChangeViewAsync(new ChangeViewForm { Target = MyTasks(), ViewId = board, Settings = Of(ViewLayout.List) }, Ct);
        SavedViewSummary changed = (await Views(_reader).GetViewAsync(Ref(MyTasks(), board), Ct)).View!;
        Assert.Equal((ViewLayout.List, true), (changed.Settings.Layout, changed.Settings.Where is null));

        await Views(_reader).DeleteViewAsync(Ref(MyTasks(), board), Ct);

        Assert.Null((await Views(_reader).GetDefaultAsync(MyTasks(), Ct)).View);
        Assert.Equal(["Apart"], (await Views(_reader).GetViewsAsync(MyTasks(), Ct)).Views.Select(view => view.Name).ToArray());
    }

    [Fact]
    public async Task Nobody_else_sees_or_changes_a_persons_My_Tasks_views_and_their_names_do_not_clash()
    {
        long mine = await Views(_reader).CreateViewAsync(On(MyTasks(), New("Board", Of(ViewLayout.Board))), Ct);
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));

        foreach (TestWorkspace.Member other in new[] { _mona, lead, _workspace.Admin })
        {
            Assert.Empty((await Views(other).GetViewsAsync(MyTasks(), Ct)).Views);
            Assert.Null((await Views(other).GetViewAsync(Ref(MyTasks(), mine), Ct)).View);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(other).RenameViewAsync(new RenameViewForm { Target = MyTasks(), ViewId = mine, Name = "Theirs" }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(other).ChangeViewAsync(new ChangeViewForm { Target = MyTasks(), ViewId = mine, Settings = Of(ViewLayout.List) }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(other).SetDefaultViewAsync(Ref(MyTasks(), mine), Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(other).DeleteViewAsync(Ref(MyTasks(), mine), Ct));
        }

        await Views(_mona).CreateViewAsync(On(MyTasks(), New("Board", Of(ViewLayout.List))), Ct);
        await TestWorkspace.AssertRefusedAsync(Refusal.ViewNameTaken, () => Views(_reader).CreateViewAsync(On(MyTasks(), New("BOARD", Of(ViewLayout.List))), Ct));
        Assert.Equal(ViewLayout.Board, (await Views(_reader).GetViewAsync(Ref(MyTasks(), mine), Ct)).View!.Settings.Layout);
    }

    [Fact]
    public async Task A_personal_views_id_finds_nothing_on_a_shared_page()
    {
        long mine = await Views(_mona).CreateViewAsync(On(MyTasks(), New("Board", Of(ViewLayout.Board))), Ct);
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));

        foreach ((TestWorkspace.Member member, SavedViewTarget page) in new[] { (_mona, Project(_project)), (lead, Intake(_art)) })
        {
            Assert.Empty((await Views(member).GetViewsAsync(page, Ct)).Views);
            Assert.Null((await Views(member).GetViewAsync(Ref(page, mine), Ct)).View);
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(member).RenameViewAsync(new RenameViewForm { Target = page, ViewId = mine, Name = "Shared" }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(member).ChangeViewAsync(new ChangeViewForm { Target = page, ViewId = mine, Settings = Of(ViewLayout.List) }, Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(member).SetDefaultViewAsync(Ref(page, mine), Ct));
            await TestWorkspace.AssertRefusedAsync(Refusal.UnknownNamedView, () => Views(member).DeleteViewAsync(Ref(page, mine), Ct));
        }
    }

    [Fact]
    public async Task Two_My_Tasks_views_made_at_once_under_one_name_leave_one()
    {
        Task<long>[] makes = [.. Enumerable.Range(0, 4).Select(_ => Views(_mona).CreateViewAsync(On(MyTasks(), New("Same", Of(ViewLayout.List))), Ct))];

        await Task.WhenAll(makes.Select(make => Task.WhenAny(make)));

        Assert.Equal(1, makes.Count(make => make.IsCompletedSuccessfully));
        Assert.Single((await Views(_mona).GetViewsAsync(MyTasks(), Ct)).Views);
    }

    [Fact]
    public async Task The_lead_and_Dispatchers_of_a_team_above_manage_the_views_of_an_Intake_below()
    {
        long design = await _workspace.CreateTeamAsync("Design", _art);
        TestWorkspace.Member aboveLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        TestWorkspace.Member aboveDispatcher = await _workspace.AddPersonToAsync("Lina Haddad", (_art, TeamRole.Dispatcher));
        TestWorkspace.Member sideMember = await _workspace.AddPersonToAsync("Huda Karim", (design, TeamRole.Member));

        long id = await Views(aboveLead).CreateViewAsync(On(Intake(design), New("Oldest", Of(ViewLayout.List))), Ct);
        await Views(aboveDispatcher).RenameViewAsync(new RenameViewForm { Target = Intake(design), ViewId = id, Name = "Waiting longest" }, Ct);
        await Views(aboveDispatcher).SetDefaultViewAsync(Ref(Intake(design), id), Ct);
        await Views(aboveLead).DeleteViewAsync(Ref(Intake(design), id), Ct);

        Assert.Empty((await Views(sideMember).GetViewsAsync(Intake(design), Ct)).Views);
        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(sideMember).CreateViewAsync(On(Intake(design), New("Mine", Of(ViewLayout.List))), Ct));
    }

    private static NewViewForm New(string name, SavedViewSettings settings) => new() { Name = name, Settings = settings };

    private static NewViewForm On(SavedViewTarget target, NewViewForm form)
    {
        form.Target = target;
        return form;
    }

    private static SavedViewSettings Of(ViewLayout layout) => new() { Layout = layout };

    private static SavedViewSettings Of(ViewLayout layout, FilterGroup where) => new() { Layout = layout, Where = where };


    private static ViewReference Ref(SavedViewTarget target, long viewId) => new() { Target = target, ViewId = viewId };

    private static SavedViewTarget Project(long projectId) => new() { Page = SavedViewPage.Project, ProjectId = projectId };

    private static SavedViewTarget MyTasks() => new() { Page = SavedViewPage.MyTasks };

    private static SavedViewTarget Intake(long teamId) => new() { Page = SavedViewPage.Intake, TeamId = teamId };

    private ISavedViewService Views(TestWorkspace.Member member) => _workspace.Server.Api<ISavedViewService>(member.Browser);
}
