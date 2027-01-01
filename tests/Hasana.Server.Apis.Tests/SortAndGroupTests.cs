using Hasana.Application.Filtering;
using Hasana.Application.Intake;
using Hasana.Application.Projects;
using Hasana.Application.ProjectTemplates;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;

namespace Hasana.Server.Apis.Tests;

public sealed class SortAndGroupTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _spring;

    private SavedViewTarget Spring => new() { Page = SavedViewPage.Project, ProjectId = _spring };

    private ISavedViewService Views => _workspace.Server.Api<ISavedViewService>(_mona.Browser);

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _spring = await _mona.CreateProjectAsync("Spring release", _art);
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_project_sorts_by_assignee_status_name_and_created_date()
    {
        TestWorkspace.Member ali = await _workspace.AddPersonToAsync("ali Haddad", (_art, TeamRole.Member));
        long boots = await _mona.QuickAddAsync(_spring, "boots");
        long cape = await _mona.QuickAddAsync(_spring, "Cape");
        long armour = await _mona.QuickAddAsync(_spring, "Armour");
        await _mona.AssignAsync(boots, _mona.Id);
        await _mona.AssignAsync(armour, ali.Id);
        await SetStatusAsync(boots, WorkStatus.Done);
        await SetStatusAsync(cape, WorkStatus.InProgress);
        await _mona.Homes.MoveTaskAsync(new MoveTaskForm { TaskId = armour, ProjectId = _spring, NeighbourId = boots }, Ct);

        Assert.Equal([armour, boots, cape], await SortedAsync(TaskSort.Position));
        Assert.Equal([armour, boots, cape], await SortedAsync(TaskSort.Assignee));
        Assert.Equal([boots, armour, cape], await SortedAsync(TaskSort.Assignee, isDescending: true));
        Assert.Equal([armour, cape, boots], await SortedAsync(TaskSort.Status));
        Assert.Equal([boots, cape, armour], await SortedAsync(TaskSort.Status, isDescending: true));
        Assert.Equal([armour, boots, cape], await SortedAsync(TaskSort.Name));
        Assert.Equal([cape, boots, armour], await SortedAsync(TaskSort.Name, isDescending: true));
        Assert.Equal([boots, cape, armour], await SortedAsync(TaskSort.CreatedAt));
        Assert.Equal([armour, cape, boots], await SortedAsync(TaskSort.CreatedAt, isDescending: true));
    }

    [Fact]
    public async Task An_Intake_sorts_by_name()
    {
        long cape = await _mona.QuickAddAsync(_spring, "Cape");
        long boots = await _mona.QuickAddAsync(_spring, "boots");
        await _mona.AssignTeamAsync(cape, _art);
        await _mona.AssignTeamAsync(boots, _art);

        IReadOnlyList<IntakeGroup> read = await _workspace.Server.Api<IIntakeService>(_mona.Browser).GetIntakeAsync(new IntakeQuery { TeamId = _art, Sort = TaskSort.Name }, Ct);

        Assert.Equal([boots, cape], read.SelectMany(group => group.Tasks).Select(task => task.Id));
    }

    [Fact]
    public async Task A_project_grouped_by_a_Dropdown_field_carries_its_options_in_order_and_each_tasks_own()
    {
        long small = await _mona.QuickAddAsync(_spring, "Boots");
        long none = await _mona.QuickAddAsync(_spring, "Cape");
        CustomFieldSummary size = await FieldAsync("Size", "Small", "Large");
        CustomFieldSummary notes = await FieldAsync("Notes");
        await _mona.Fields.SetFieldValueAsync(new SetFieldValueForm { TaskId = small, FieldId = size.Id, OptionId = size.Options[0].Id }, Ct);

        ProjectDetail grouped = await ReadAsync(new ProjectQuery { ProjectId = _spring, GroupFieldId = size.Id });

        Assert.Equal((size.Id, "Size"), (grouped.GroupField!.Id, grouped.GroupField.Name));
        Assert.Equal(["Small", "Large"], grouped.GroupField.Options.Select(option => option.Name));
        Assert.Equal(size.Options[0].Id, RowOf(grouped, small).Facets.ValueOf(size.Id)!.OptionId);
        Assert.Null(RowOf(grouped, none).Facets.ValueOf(size.Id));
        Assert.Null((await ReadAsync(new ProjectQuery { ProjectId = _spring, GroupFieldId = notes.Id })).GroupField);
        Assert.Null((await ReadAsync(new ProjectQuery { ProjectId = _spring })).GroupField);
    }

    [Fact]
    public async Task A_row_tells_when_its_task_was_completed()
    {
        long open = await _mona.QuickAddAsync(_spring, "Boots");
        long closed = await _mona.QuickAddAsync(_spring, "Cape");
        await SetStatusAsync(closed, WorkStatus.Done);

        ProjectDetail project = await ReadAsync(new ProjectQuery { ProjectId = _spring, Filter = TaskFilter.All });

        Assert.Null(RowOf(project, open).ClosedAt);
        Assert.NotNull(RowOf(project, closed).ClosedAt);
        Assert.NotNull(RowOf(project, open).CreatedAt);
    }

    [Fact]
    public async Task A_view_keeps_what_it_groups_by_until_the_field_leaves_the_project()
    {
        CustomFieldSummary size = await FieldAsync("Size", "Small", "Large");
        CustomFieldSummary notes = await FieldAsync("Notes");
        long byDue = await ViewAsync("Due", new SavedViewSettings { GroupBy = TaskGroupBy.DueDate, GroupFieldId = size.Id });
        long bySize = await ViewAsync("Size", new SavedViewSettings { GroupBy = TaskGroupBy.Field, GroupFieldId = size.Id });
        long byNotes = await ViewAsync("Notes", new SavedViewSettings { GroupBy = TaskGroupBy.Field, GroupFieldId = notes.Id });
        long byNothing = await ViewAsync("Nothing", new SavedViewSettings { GroupBy = TaskGroupBy.Field });

        Assert.Equal(new TaskGrouping(TaskGroupBy.DueDate), (await SettingsAsync(_spring, byDue)).Grouping);
        Assert.Equal(TaskGrouping.ByField(size.Id), (await SettingsAsync(_spring, bySize)).Grouping);
        Assert.Equal(TaskGrouping.NONE, (await SettingsAsync(_spring, byNotes)).Grouping);
        Assert.Equal(TaskGrouping.NONE, (await SettingsAsync(_spring, byNothing)).Grouping);
        Assert.False((await SettingsAsync(_spring, bySize)).IsSameAs(new SavedViewSettings()));

        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = size.Id, IsListed = false }, Ct);

        Assert.Equal(TaskGrouping.NONE, (await SettingsAsync(_spring, bySize)).Grouping);
        Assert.Null((await SettingsAsync(_spring, bySize)).GroupFieldId);
    }

    [Fact]
    public async Task My_Tasks_keep_the_sorts_they_offer_and_no_grouping()
    {
        SavedViewTarget mine = new() { Page = SavedViewPage.MyTasks };

        await Views.SaveDefaultAsync(new SaveDefaultForm { Target = mine, Settings = new SavedViewSettings { Sort = TaskSort.Name, GroupBy = TaskGroupBy.Status } }, Ct);
        SavedViewSettings byName = (await Views.GetDefaultAsync(mine, Ct)).View!.Settings;
        await Views.SaveDefaultAsync(new SaveDefaultForm { Target = mine, Settings = new SavedViewSettings { Sort = TaskSort.Assignee } }, Ct);
        SavedViewSettings byAssignee = (await Views.GetDefaultAsync(mine, Ct)).View!.Settings;
        await Views.SaveDefaultAsync(new SaveDefaultForm { Target = mine, Settings = new SavedViewSettings { Sort = TaskSort.PushCount } }, Ct);
        SavedViewSettings byPushes = (await Views.GetDefaultAsync(mine, Ct)).View!.Settings;

        Assert.Equal((TaskSort.Name, TaskGrouping.NONE), (byName.Sort, byName.Grouping));
        Assert.Equal((TaskSort.Assignee, TaskSort.Position), (byAssignee.Sort, byPushes.Sort));
    }

    [Fact]
    public async Task A_project_template_carries_what_a_view_groups_by_to_the_projects_own_field()
    {
        CustomFieldSummary size = await FieldAsync("Size", "Small", "Large");
        await ViewAsync("Size", new SavedViewSettings { GroupBy = TaskGroupBy.Field, GroupFieldId = size.Id });

        (ProjectTemplateDetail held, long made) = await MakeFromTemplateAsync();

        Assert.Equal(TaskGrouping.ByField(held.Fields.Single().Id!.Value), held.Views.Single().Settings.Grouping);
        long view = (await Views.GetViewsAsync(new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = made }, Ct)).Views.Single().Id;
        long madeField = (await _mona.Fields.GetProjectFieldsAsync(made, Ct)).Single().Id;
        Assert.Equal(TaskGrouping.ByField(madeField), (await SettingsAsync(made, view)).Grouping);
    }

    [Fact]
    public async Task A_project_sorts_by_a_Custom_field_of_each_kind_with_tasks_without_a_value_last()
    {
        long none = await _mona.QuickAddAsync(_spring, "Anvil");
        long high = await _mona.QuickAddAsync(_spring, "Boots");
        long low = await _mona.QuickAddAsync(_spring, "Cape");
        CustomFieldSummary size = await FieldAsync("Size", "Small", "Large");
        CustomFieldSummary notes = await FieldAsync("Notes");
        CustomFieldSummary points = await FieldAsync(new NewCustomFieldForm { ProjectId = _spring, Name = "Points", Kind = CustomFieldKind.Number });
        CustomFieldSummary ships = await FieldAsync(new NewCustomFieldForm { ProjectId = _spring, Name = "Ships", Kind = CustomFieldKind.Date });
        CustomFieldSummary effort = await FieldAsync(new NewCustomFieldForm { ProjectId = _spring, Name = "Effort", Kind = CustomFieldKind.Duration });
        await SetAsync(new SetFieldValueForm { TaskId = high, FieldId = size.Id, OptionId = size.Options[1].Id }, new SetFieldValueForm { TaskId = low, FieldId = size.Id, OptionId = size.Options[0].Id });
        await SetAsync(new SetFieldValueForm { TaskId = high, FieldId = notes.Id, Text = "beta" }, new SetFieldValueForm { TaskId = low, FieldId = notes.Id, Text = "Alpha" });
        await SetAsync(new SetFieldValueForm { TaskId = high, FieldId = points.Id, Number = 10 }, new SetFieldValueForm { TaskId = low, FieldId = points.Id, Number = 9.5m });
        await SetAsync(new SetFieldValueForm { TaskId = high, FieldId = ships.Id, Date = new DateOnly(2027, 2, 1) }, new SetFieldValueForm { TaskId = low, FieldId = ships.Id, Date = new DateOnly(2027, 1, 9) });
        await SetAsync(new SetFieldValueForm { TaskId = high, FieldId = effort.Id, Seconds = 7200 }, new SetFieldValueForm { TaskId = low, FieldId = effort.Id, Seconds = 3600 });

        foreach (CustomFieldSummary field in new[] { size, notes, points, ships, effort })
        {
            Assert.Equal([low, high, none], await SortedAsync(TaskOrdering.ByField(field.Id)));
            Assert.Equal([high, low, none], await SortedAsync(TaskOrdering.ByField(field.Id, isDescending: true)));
        }
    }

    [Fact]
    public async Task A_project_asked_to_sort_by_a_field_it_does_not_list_keeps_the_section_order()
    {
        long boots = await _mona.QuickAddAsync(_spring, "Boots");
        long armour = await _mona.QuickAddAsync(_spring, "Armour");
        CustomFieldSummary notes = await FieldAsync("Notes");
        await SetAsync(new SetFieldValueForm { TaskId = armour, FieldId = notes.Id, Text = "first" });
        ProjectQuery query = new() { ProjectId = _spring, Sort = TaskSort.Field, SortFieldId = notes.Id };

        Assert.Equal(TaskSort.Field, (await ReadAsync(query)).Sort);
        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes.Id, IsListed = false }, Ct);

        Assert.Equal(TaskSort.Position, (await ReadAsync(query)).Sort);
        Assert.Equal([boots, armour], await SortedAsync(TaskOrdering.ByField(notes.Id)));
        Assert.Equal([boots, armour], await SortedAsync(TaskSort.Field));
    }

    [Fact]
    public async Task A_view_keeps_the_field_it_sorts_by_until_the_field_leaves_the_project()
    {
        CustomFieldSummary notes = await FieldAsync("Notes");
        TaskOrdering byNotes = TaskOrdering.ByField(notes.Id, isDescending: true);
        long view = await ViewAsync("Notes", new SavedViewSettings { Ordering = byNotes });
        long byNothing = await ViewAsync("Nothing", new SavedViewSettings { Sort = TaskSort.Field });

        Assert.Equal(byNotes, (await SettingsAsync(_spring, view)).Ordering);
        Assert.False((await SettingsAsync(_spring, view)).IsSameAs(new SavedViewSettings { Ordering = TaskOrdering.ByField(notes.Id + 1, isDescending: true) }));
        Assert.Equal(TaskOrdering.NONE, (await SettingsAsync(_spring, byNothing)).Ordering);

        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes.Id, IsListed = false }, Ct);

        Assert.Equal(TaskOrdering.NONE, (await SettingsAsync(_spring, view)).Ordering);
    }

    [Fact]
    public async Task A_project_template_carries_what_a_view_sorts_by_to_the_projects_own_field()
    {
        CustomFieldSummary notes = await FieldAsync("Notes");
        await ViewAsync("Notes", new SavedViewSettings { Ordering = TaskOrdering.ByField(notes.Id, isDescending: true) });

        (ProjectTemplateDetail held, long made) = await MakeFromTemplateAsync();

        Assert.Equal(TaskOrdering.ByField(held.Fields.Single().Id!.Value, isDescending: true), held.Views.Single().Settings.Ordering);
        long view = (await Views.GetViewsAsync(new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = made }, Ct)).Views.Single().Id;
        long madeField = (await _mona.Fields.GetProjectFieldsAsync(made, Ct)).Single().Id;
        Assert.Equal(TaskOrdering.ByField(madeField, isDescending: true), (await SettingsAsync(made, view)).Ordering);
    }

    [Fact]
    public async Task A_project_tells_how_many_tasks_it_lists_whatever_the_filters_hide()
    {
        await _mona.QuickAddAsync(_spring, "Boots");
        long closed = await _mona.QuickAddAsync(_spring, "Cape");
        await SetStatusAsync(closed, WorkStatus.Done);

        Assert.Null((await ReadAsync(new ProjectQuery { ProjectId = _spring })).Totals);
        long design = await _mona.Projects.AddSectionAsync(new NewSectionForm { ProjectId = _spring, Name = "Design" }, Ct);
        await _mona.QuickAddAsync(new QuickAddForm { ProjectId = _spring, Name = "Gloves", SectionId = design });

        ProjectDetail open = await ReadAsync(new ProjectQuery { ProjectId = _spring, Filter = TaskFilter.Incomplete });
        ProjectDetail narrowed = await ReadAsync(new ProjectQuery { ProjectId = _spring, Where = new FilterGroup { Conditions = [new FilterCondition { Field = FilterField.Status, Operator = FilterOperator.Is, Values = [nameof(WorkStatus.Done)] }] } });

        Assert.Equal(new TaskTotals(3, 2, 1, null), open.Totals);
        Assert.Equal(open.Totals, narrowed.Totals);
    }

    private static TaskRow RowOf(ProjectDetail project, long taskId) => project.Sections.SelectMany(section => section.Tasks).Single(task => task.Id == taskId);

    private Task SetStatusAsync(long taskId, WorkStatus status) => _mona.Tasks.SetStatusAsync(new TaskStatusForm { TaskId = taskId, Status = status }, Ct);

    private Task<ProjectDetail> ReadAsync(ProjectQuery query) => _mona.Projects.GetProjectAsync(query, Ct);

    private Task<long[]> SortedAsync(TaskSort sort, bool isDescending = false) => SortedAsync(new TaskOrdering(sort, isDescending));

    private async Task<long[]> SortedAsync(TaskOrdering ordering)
    {
        ProjectDetail read = await ReadAsync(new ProjectQuery { ProjectId = _spring, Filter = TaskFilter.All, Sort = ordering.By, IsSortDescending = ordering.IsDescending, SortFieldId = ordering.FieldId });
        return read.Sections.SelectMany(section => section.Tasks).Select(task => task.Id).ToArray();
    }

    private async Task SetAsync(params SetFieldValueForm[] values)
    {
        foreach (SetFieldValueForm value in values)
            await _mona.Fields.SetFieldValueAsync(value, Ct);
    }

    private async Task<(ProjectTemplateDetail Held, long ProjectId)> MakeFromTemplateAsync()
    {
        IProjectTemplateService templates = _workspace.Server.Api<IProjectTemplateService>(_mona.Browser);
        long template = await templates.SaveProjectAsTemplateAsync(new ProjectAsTemplateForm { ProjectId = _spring, TeamId = _art, Name = "Release" }, Ct);
        ProjectTemplateDetail held = await templates.GetTemplateAsync(template, Ct);
        return (held, (await templates.CreateProjectAsync(new ProjectFromTemplateForm { TemplateId = template, TeamId = _art, OwnerId = _mona.Id, Name = "Summer release" }, Ct)).ProjectId);
    }

    private Task<CustomFieldSummary> FieldAsync(string name, params string[] options) =>
        FieldAsync(new NewCustomFieldForm { ProjectId = _spring, Name = name, Kind = options.Length == 0 ? CustomFieldKind.Text : CustomFieldKind.Dropdown, OptionNames = options });

    private async Task<CustomFieldSummary> FieldAsync(NewCustomFieldForm form)
    {
        long id = await _mona.Fields.CreateCustomFieldAsync(form, Ct);
        return (await _mona.Fields.GetProjectFieldsAsync(_spring, Ct)).Single(field => field.Id == id);
    }

    private Task<long> ViewAsync(string name, SavedViewSettings settings) => Views.CreateViewAsync(new NewViewForm { Target = Spring, Name = name, Settings = settings }, Ct);

    private async Task<SavedViewSettings> SettingsAsync(long projectId, long viewId) =>
        (await Views.GetViewAsync(new ViewReference { Target = new SavedViewTarget { Page = SavedViewPage.Project, ProjectId = projectId }, ViewId = viewId }, Ct)).View!.Settings;
}
