using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Inbox;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;
using Hasana.Domain.Visibility;

namespace Hasana.Server.Apis.Tests;

public sealed class SavedViewTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _sara = null!;
    private TestWorkspace.Member _outsider = null!;
    private long _art;
    private long _project;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartIsolatedAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        long audio = await _workspace.CreateTeamAsync("Audio");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _sara = await _workspace.AddPersonToAsync("Sara Nasser", (_art, TeamRole.Member));
        _outsider = await _workspace.AddPersonToAsync("Omar Aziz", (audio, TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Whoever_may_change_a_project_saves_its_shared_default_as_a_named_view_record_and_everyone_who_reads_it_gets_it()
    {
        FilterGroup where = new() { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] };
        SavedViewSettings settings = new()
        {
            Layout = ViewLayout.Board,
            CompletionFilter = TaskFilter.CompletedOnly,
            WindowDays = 30,
            Where = where,
            Sort = TaskSort.DueDate,
            IsSortDescending = true,
            IsDoneGrouped = true,
        };
        PageDefault none = await Views(_outsider).GetDefaultAsync(Project(_project), Ct);

        await Views(_mona).SaveDefaultAsync(new SaveDefaultForm { Target = Project(_project), Settings = settings }, Ct);

        PageDefault mine = await Views(_mona).GetDefaultAsync(Project(_project), Ct);
        PageDefault seen = await Views(_outsider).GetDefaultAsync(Project(_project), Ct);
        Assert.Null(none.View);
        Assert.False(none.CanSave);
        Assert.True(mine.CanSave);
        Assert.False(seen.CanSave);
        Assert.Equal((SavedView.DEFAULT_NAME, true), (seen.View!.Name, seen.View.IsDefault));
        SavedViewSettings read = seen.View.Settings;
        Assert.Equal((ViewLayout.Board, TaskFilter.CompletedOnly, 30, TaskSort.DueDate, true, true), (read.Layout, read.CompletionFilter, read.WindowDays, read.Sort, read.IsSortDescending, read.IsDoneGrouped));
        Assert.Equal(FilterValues.ME, Assert.Single(read.Where!.Conditions).Values.Single());
        await using HasanaDbContext db = _workspace.OpenDatabase();
        SavedView row = await db.SavedViews.SingleAsync(Ct);
        Assert.Equal(row.Id, seen.View.Id);
        Assert.Equal((SavedView.DEFAULT_NAME, true, SavedViewPage.Project, _project), (row.Name, row.IsDefault, row.Page, row.ProjectId));
        Assert.Null(row.OwnerId);
    }

    [Fact]
    public async Task Saving_again_replaces_the_default_and_the_last_save_wins_even_when_two_first_saves_race()
    {
        long other = await _mona.CreateProjectAsync("Autumn release", _art);

        await Task.WhenAll(
            Views(_mona).SaveDefaultAsync(Save(Project(other), ViewLayout.Board), Ct),
            Views(_sara).SaveDefaultAsync(Save(Project(other), ViewLayout.List), Ct));
        await Views(_sara).SaveDefaultAsync(Save(Project(other), ViewLayout.Board), Ct);

        Assert.Equal(ViewLayout.Board, (await Views(_mona).GetDefaultAsync(Project(other), Ct)).View!.Settings.Layout);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal(1, await db.SavedViews.CountAsync(view => view.ProjectId == other, Ct));
    }

    [Fact]
    public async Task Someone_who_cannot_change_the_project_is_refused_and_a_project_they_cannot_read_is_unknown()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));

        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(_outsider).SaveDefaultAsync(Save(Project(_project), ViewLayout.Board), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Views(_outsider).GetDefaultAsync(Project(secret), Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => Views(_outsider).SaveDefaultAsync(Save(Project(secret), ViewLayout.Board), Ct));
        Assert.Null((await Views(_mona).GetDefaultAsync(Project(_project), Ct)).View);
    }

    [Fact]
    public async Task An_Intake_default_is_saved_by_the_teams_lead_and_Dispatchers_and_those_of_teams_above()
    {
        long design = await _workspace.CreateTeamAsync("Design", _art);
        TestWorkspace.Member parentLead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        TestWorkspace.Member dispatcher = await _workspace.AddPersonToAsync("Lina Haddad", (design, TeamRole.Dispatcher));
        TestWorkspace.Member member = await _workspace.AddPersonToAsync("Huda Karim", (design, TeamRole.Member));
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Rania Said", (design, TeamRole.Lead));
        SaveDefaultForm form = Save(Intake(design), ViewLayout.List);

        await TestWorkspace.AssertRefusedAsync(Refusal.SavedDefaultNotAllowed, () => Views(member).SaveDefaultAsync(form, Ct));
        await Views(lead).SaveDefaultAsync(form, Ct);
        await Views(dispatcher).SaveDefaultAsync(form, Ct);
        form.Settings.Sort = TaskSort.PushCount;
        await Views(parentLead).SaveDefaultAsync(form, Ct);

        PageDefault seenByMember = await Views(member).GetDefaultAsync(Intake(design), Ct);
        Assert.False(seenByMember.CanSave);
        Assert.Equal(TaskSort.PushCount, seenByMember.View!.Settings.Sort);
        Assert.True((await Views(dispatcher).GetDefaultAsync(Intake(design), Ct)).CanSave);
        Assert.True((await Views(lead).GetDefaultAsync(Intake(design), Ct)).CanSave);
        Assert.True((await Views(parentLead).GetDefaultAsync(Intake(design), Ct)).CanSave);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTeam, () => Views(member).GetDefaultAsync(Intake(long.MaxValue), Ct));
    }

    [Fact]
    public async Task My_Tasks_and_Inbox_defaults_belong_to_the_member_alone()
    {
        SaveDefaultForm myTasks = Save(new SavedViewTarget { Page = SavedViewPage.MyTasks }, ViewLayout.List);
        myTasks.Settings.Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["cape"] }] };
        SaveDefaultForm inbox = Save(new SavedViewTarget { Page = SavedViewPage.Inbox }, ViewLayout.List);
        inbox.Settings.Queue = InboxQueue.ReviewsForMe;

        await Views(_mona).SaveDefaultAsync(myTasks, Ct);
        await Views(_mona).SaveDefaultAsync(inbox, Ct);

        PageDefault monaTasks = await Views(_mona).GetDefaultAsync(myTasks.Target, Ct);
        Assert.True(monaTasks.CanSave);
        Assert.Equal("cape", Assert.Single(monaTasks.View!.Settings.Where!.Conditions).Values.Single());
        Assert.Equal(InboxQueue.ReviewsForMe, (await Views(_mona).GetDefaultAsync(inbox.Target, Ct)).View!.Settings.Queue);
        Assert.Null((await Views(_sara).GetDefaultAsync(myTasks.Target, Ct)).View);
        Assert.Null((await Views(_sara).GetDefaultAsync(inbox.Target, Ct)).View);
    }

    [Fact]
    public async Task A_condition_naming_something_gone_stays_in_the_default_but_narrows_nothing_until_it_is_saved_again()
    {
        long inCape = await _mona.QuickAddAsync(_project, "Rig the cape");
        long walk = await _mona.QuickAddAsync(_project, "Judge the walk");
        long section = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _project, Name = "Fittings" }, Ct);
        await _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _project, Name = "Urgent" }, Ct);
        long tag = (await Filters(_mona).GetChoicesAsync(_project, Ct)).Tags.Single().Id;
        long field = await _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _project, Name = "Size", Kind = CustomFieldKind.Dropdown, OptionNames = ["Big"] }, Ct);
        FilterCondition live = new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["cape"] };
        FilterCondition gone = new() { Field = FilterField.Tag, Operator = FilterOperator.Is, Values = [tag.ToString()] };
        FilterCondition fieldCondition = new() { Field = FilterField.CustomField, Operator = FilterOperator.Is, CustomName = "size", CustomKind = CustomFieldKind.Dropdown, Values = ["Big"] };
        FilterCondition goneSection = new() { Field = FilterField.Section, Operator = FilterOperator.Is, Values = [section.ToString()] };
        FilterCondition gonePerson = new() { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [_sara.Id.ToString()] };
        FilterCondition me = new() { Field = FilterField.Assignee, Operator = FilterOperator.IsNot, Values = [FilterValues.ME] };
        SaveDefaultForm form = Save(Project(_project), ViewLayout.List);
        form.Settings.Where = new FilterGroup { Conditions = [live, gone, fieldCondition, goneSection, gonePerson, me] };
        await Views(_mona).SaveDefaultAsync(form, Ct);
        Assert.All((await Views(_mona).GetDefaultAsync(Project(_project), Ct)).View!.Settings.Where!.Conditions, condition => Assert.False(condition.IsUnavailable));

        await _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = _project, TagId = tag }, Ct);
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = field, IsListed = false }, Ct);
        await _mona.Projects.RemoveSectionAsync(new RemoveSectionForm { OwnerId = _project, SectionId = section }, Ct);
        await _workspace.Server.Api<IPersonService>(_workspace.Admin.Browser).DeactivateAsync(_sara.Id, Ct);

        FilterGroup read = (await Views(_mona).GetDefaultAsync(Project(_project), Ct)).View!.Settings.Where!;
        Assert.Equal([false, true, true, true, true, false], read.Conditions.Select(condition => condition.IsUnavailable).ToArray());
        ProjectDetail detail = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Where = new FilterGroup { Conditions = [read.Conditions[1], read.Conditions[4]] } }, Ct);
        Assert.Equal([inCape, walk], detail.Sections.SelectMany(part => part.Tasks).Select(task => task.Id).Order().ToArray());

        form.Settings.Where = new FilterGroup { Conditions = [live] };
        await Views(_mona).SaveDefaultAsync(form, Ct);
        Assert.All((await Views(_mona).GetDefaultAsync(Project(_project), Ct)).View!.Settings.Where!.Conditions, condition => Assert.False(condition.IsUnavailable));
    }

    [Fact]
    public async Task A_condition_naming_what_a_reader_may_not_read_shows_to_them_as_gone_and_to_others_as_live()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        SaveDefaultForm form = Save(Project(_project), ViewLayout.List);
        form.Settings.Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Project, Operator = FilterOperator.Is, Values = [$"{secret}"] }] };
        await Views(_mona).SaveDefaultAsync(form, Ct);
        long named = await Views(_mona).CreateViewAsync(new NewViewForm { Target = Project(_project), Name = "Both", Settings = form.Settings }, Ct);

        foreach ((TestWorkspace.Member reader, bool isUnavailable) in new[] { (_outsider, true), (_mona, false) })
        {
            Assert.Equal(isUnavailable, (await Views(reader).GetDefaultAsync(Project(_project), Ct)).View!.Settings.Where!.Conditions.Single().IsUnavailable);
            FoundView found = await Views(reader).GetViewAsync(new ViewReference { Target = Project(_project), ViewId = named }, Ct);
            Assert.Equal(isUnavailable, found.View!.Settings.Where!.Conditions.Single().IsUnavailable);
        }
    }

    [Fact]
    public async Task Whether_a_condition_is_unavailable_is_the_servers_to_say_and_a_request_cannot_turn_a_live_condition_off()
    {
        long inCape = await _mona.QuickAddAsync(_project, "Rig the cape");
        await _mona.QuickAddAsync(_project, "Judge the walk");
        FilterCondition live = new() { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["cape"], IsUnavailable = true };

        ProjectDetail detail = await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Where = new FilterGroup { Conditions = [live] } }, Ct);

        Assert.Equal([inCape], detail.Sections.SelectMany(part => part.Tasks).Select(task => task.Id).ToArray());
        Assert.DoesNotContain("isUnavailable", FilterAddress.Write(new FilterGroup { Conditions = [live] }));
        Assert.False(FilterAddress.Read(FilterAddress.Write(new FilterGroup { Conditions = [live] }))!.Conditions.Single().IsUnavailable);
    }

    [Fact]
    public async Task A_default_holds_only_what_its_page_offers()
    {
        FilterGroup where = new() { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["cape"] }] };
        SavedViewSettings everything = new()
        {
            Layout = ViewLayout.Board,
            CompletionFilter = TaskFilter.CompletedOnly,
            WindowDays = 30,
            Where = where,
            Sort = TaskSort.DueDate,
            IsSortDescending = true,
            IsDoneGrouped = true,
            Queue = InboxQueue.Activity,
        };

        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));

        foreach (SavedViewTarget target in new[] { Project(_project), Intake(_art), new SavedViewTarget { Page = SavedViewPage.MyTasks }, new SavedViewTarget { Page = SavedViewPage.Inbox } })
            await Views(lead).SaveDefaultAsync(new SaveDefaultForm { Target = target, Settings = everything }, Ct);

        SavedViewSettings project = (await Views(lead).GetDefaultAsync(Project(_project), Ct)).View!.Settings;
        SavedViewSettings intake = (await Views(lead).GetDefaultAsync(Intake(_art), Ct)).View!.Settings;
        SavedViewSettings myTasks = (await Views(lead).GetDefaultAsync(new SavedViewTarget { Page = SavedViewPage.MyTasks }, Ct)).View!.Settings;
        SavedViewSettings inbox = (await Views(lead).GetDefaultAsync(new SavedViewTarget { Page = SavedViewPage.Inbox }, Ct)).View!.Settings;
        Assert.Equal((ViewLayout.Board, TaskFilter.CompletedOnly, 30, TaskSort.DueDate, true, true, null), (project.Layout, project.CompletionFilter, project.WindowDays, project.Sort, project.IsSortDescending, project.IsDoneGrouped, project.Queue));
        Assert.Equal((ViewLayout.List, (TaskFilter?)null, (int?)null, TaskSort.DueDate, true, false, (InboxQueue?)null), (intake.Layout, intake.CompletionFilter, intake.WindowDays, intake.Sort, intake.IsSortDescending, intake.IsDoneGrouped, intake.Queue));
        Assert.NotNull(intake.Where);
        Assert.Equal((ViewLayout.Board, TaskSort.DueDate, false, (InboxQueue?)null), (myTasks.Layout, myTasks.Sort, myTasks.IsSortDescending, myTasks.Queue));
        Assert.NotNull(myTasks.Where);
        Assert.Equal((InboxQueue.Activity, ViewLayout.List, TaskSort.Position), (inbox.Queue, inbox.Layout, inbox.Sort));
        Assert.Null(inbox.Where);
    }

    [Fact]
    public async Task Me_in_a_shared_default_means_each_viewer()
    {
        long monas = await _mona.QuickAddAsync(_project, "Mona's");
        await _mona.AssignAsync(monas, _mona.Id);
        long saras = await _mona.QuickAddAsync(_project, "Sara's");
        await _mona.AssignAsync(saras, _sara.Id);
        SaveDefaultForm form = Save(Project(_project), ViewLayout.List);
        form.Settings.Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Assignee, Operator = FilterOperator.Is, Values = [FilterValues.ME] }] };
        await Views(_mona).SaveDefaultAsync(form, Ct);

        FilterGroup? forSara = (await Views(_sara).GetDefaultAsync(Project(_project), Ct)).View!.Settings.Where;

        Assert.Equal([saras], (await _sara.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Where = forSara }, Ct)).Sections.SelectMany(part => part.Tasks).Select(task => task.Id).ToArray());
        Assert.Equal([monas], (await _mona.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _project, Where = forSara }, Ct)).Sections.SelectMany(part => part.Tasks).Select(task => task.Id).ToArray());
    }

    [Fact]
    public async Task The_Intake_page_filters_and_sorts_what_waits()
    {
        TestWorkspace.Member lead = await _workspace.AddPersonToAsync("Tariq Mansour", (_art, TeamRole.Lead));
        long cape = await _mona.QuickAddAsync(_project, "Rig the cape");
        long walk = await _mona.QuickAddAsync(_project, "Judge the walk");
        long boots = await _mona.QuickAddAsync(_project, "Paint the boots");
        foreach (long task in new[] { cape, walk, boots })
            await _mona.AssignTeamAsync(task, _art);

        await SetDueAsync(cape, new DateOnly(2027, 3, 1));
        await SetDueAsync(walk, new DateOnly(2027, 2, 1));

        Assert.Equal([cape, walk, boots], await WaitingAsync(lead, new IntakeQuery { TeamId = _art }));
        Assert.Equal([boots, walk, cape], await WaitingAsync(lead, new IntakeQuery { TeamId = _art, IsSortDescending = true }));
        Assert.Equal([walk, cape, boots], await WaitingAsync(lead, new IntakeQuery { TeamId = _art, Sort = TaskSort.DueDate }));
        Assert.Equal([cape, walk, boots], await WaitingAsync(lead, new IntakeQuery { TeamId = _art, Sort = TaskSort.DueDate, IsSortDescending = true }));
        Assert.Equal([cape], await WaitingAsync(lead, new IntakeQuery { TeamId = _art, Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Name, Operator = FilterOperator.Contains, Values = ["cape"] }] } }));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => WaitingAsync(lead, new IntakeQuery { TeamId = _art, Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Before }] } }));
    }

    [Fact]
    public async Task A_page_that_cannot_hold_a_default_or_a_default_that_cannot_run_is_refused()
    {
        SaveDefaultForm badSort = Save(Project(_project), ViewLayout.List);
        badSort.Settings.Sort = (TaskSort)99;
        SaveDefaultForm badWindow = Save(Project(_project), ViewLayout.List);
        badWindow.Settings.WindowDays = 0;
        SaveDefaultForm badFilter = Save(Project(_project), ViewLayout.List);
        badFilter.Settings.Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Before }] };

        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedViewTarget, () => Views(_mona).GetDefaultAsync(new SavedViewTarget { Page = SavedViewPage.Project }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedViewTarget, () => Views(_mona).GetDefaultAsync(new SavedViewTarget { Page = SavedViewPage.MyTasks, ProjectId = _project }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedViewTarget, () => Views(_mona).GetDefaultAsync(new SavedViewTarget { Page = (SavedViewPage)99 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidSavedViewSettings, () => Views(_mona).SaveDefaultAsync(badSort, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidCompletionWindow, () => Views(_mona).SaveDefaultAsync(badWindow, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.InvalidFilter, () => Views(_mona).SaveDefaultAsync(badFilter, Ct));
    }

    private static SavedViewTarget Project(long projectId) => new() { Page = SavedViewPage.Project, ProjectId = projectId };

    private static SavedViewTarget Intake(long teamId) => new() { Page = SavedViewPage.Intake, TeamId = teamId };

    private static SaveDefaultForm Save(SavedViewTarget target, ViewLayout layout) => new() { Target = target, Settings = new SavedViewSettings { Layout = layout } };

    private ISavedViewService Views(TestWorkspace.Member member) => _workspace.Server.Api<ISavedViewService>(member.Browser);

    private ITaskFilterService Filters(TestWorkspace.Member member) => _workspace.Server.Api<ITaskFilterService>(member.Browser);

    private async Task SetDueAsync(long taskId, DateOnly due)
    {
        await using HasanaDbContext db = _workspace.OpenDatabase();
        await db.Tasks.Where(task => task.Id == taskId).ExecuteUpdateAsync(setters => setters.SetProperty(task => task.DueDate, due), Ct);
    }

    private async Task<long[]> WaitingAsync(TestWorkspace.Member member, IntakeQuery query) =>
        (await _workspace.Server.Api<IIntakeService>(member.Browser).GetIntakeAsync(query, Ct)).Single(group => group.TeamId == query.TeamId).Tasks.Select(row => row.Id).ToArray();
}
