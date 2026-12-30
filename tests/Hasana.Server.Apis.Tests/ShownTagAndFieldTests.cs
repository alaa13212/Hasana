using Hasana.Application.Comments;
using Hasana.Application.Inbox;
using Hasana.Application.LiveUpdates;
using Hasana.Application.Projects;
using Hasana.Application.Tasks;
using Hasana.Application.Views;
using Hasana.Domain.Inbox;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Views;
using Hasana.Domain.Visibility;
using Hasana.Server.Client.LiveUpdates;

namespace Hasana.Server.Apis.Tests;

public sealed class ShownTagAndFieldTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _suffix = $"-{postgres.NextUniqueId()}";
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _omar = null!;
    private long _art;
    private long _spring;
    private long _task;

    private SavedViewTarget Spring => new() { Page = SavedViewPage.Project, ProjectId = _spring };

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _omar = await _workspace.AddPersonAsync("Omar Haddad");
        _spring = await _mona.CreateProjectAsync("Spring release", (_art, ItemVisibility.Public));
        _task = await _mona.QuickAddAsync(_spring, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Theory]
    [InlineData(ViewLayout.List)]
    [InlineData(ViewLayout.Board)]
    public async Task A_row_carries_the_tasks_tags_by_name_and_its_values_for_the_fields_asked_for_alone(ViewLayout layout)
    {
        await TagAsync((_task, _spring), "Urgent");
        await TagAsync((_task, _spring), "Hero");
        long notes = await FieldAsync((_spring, "Notes", CustomFieldKind.Text));
        long points = await FieldAsync((_spring, "Points", CustomFieldKind.Number));
        long size = await FieldAsync((_spring, "Size", CustomFieldKind.Dropdown), "Small", "Large");
        long large = (await _mona.Fields.GetProjectFieldsAsync(_spring, Ct)).Single(field => field.Id == size).Options[1].Id;
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = notes, Text = "Needs a villain" });
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = points, Number = 3.5m });
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = size, OptionId = large });

        ProjectDetail plain = await ReadAsync((_mona, layout));
        ProjectDetail asked = await ReadAsync((_mona, layout), points, size);

        Assert.Equal([Named("Hero"), Named("Urgent")], RowOf(plain, _task).Facets.Tags.Select(tag => tag.Name));
        Assert.Empty(RowOf(plain, _task).Facets.Values);
        Assert.Equal([(notes, "Notes"), (points, "Points"), (size, "Size")], plain.Fields.Select(field => (field.Id, field.Name)));
        Assert.Equal([new TaskRowValue(points, null, 3.5m), new TaskRowValue(size, "Large", null, large)], RowOf(asked, _task).Facets.Values);
    }

    [Fact]
    public async Task A_row_shows_no_tag_or_field_of_a_project_its_reader_may_not_read()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = secret }, Ct);
        await TagAsync((_task, secret), "Codename");
        await TagAsync((_task, _spring), "Urgent");
        long codename = await FieldAsync((secret, "Codename", CustomFieldKind.Text));
        await SetAsync(new SetFieldValueForm { TaskId = _task, FieldId = codename, Text = "Falcon" });

        TaskRow omars = RowOf(await ReadAsync((_omar, ViewLayout.List), codename), _task);
        TaskRow monas = RowOf(await ReadAsync((_mona, ViewLayout.List), codename), _task);

        Assert.Equal([Named("Urgent")], omars.Facets.Tags.Select(tag => tag.Name));
        Assert.Empty(omars.Facets.Values);
        Assert.Equal([Named("Codename"), Named("Urgent")], monas.Facets.Tags.Select(tag => tag.Name));
        Assert.Empty(monas.Facets.Values);
    }

    [Fact]
    public async Task A_subtasks_row_carries_the_tags_and_values_it_shows_through_the_projects_of_its_parent()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Head" }, Ct);
        await TagAsync((child, _spring), "Urgent");
        long notes = await FieldAsync((_spring, "Notes", CustomFieldKind.Text));
        await SetAsync(new SetFieldValueForm { TaskId = child, FieldId = notes, Text = "Round" });

        TaskRow row = Assert.Single((await _omar.Tasks.GetTaskAsync(_task, Ct)).Subtasks);

        Assert.Equal([Named("Urgent")], row.Facets.Tags.Select(tag => tag.Name));
        Assert.Equal([new TaskRowValue(notes, "Round", null)], row.Facets.Values);
    }

    [Fact]
    public async Task A_view_shows_tags_and_no_fields_until_somebody_chooses_and_leaves_out_a_field_taken_off_the_list()
    {
        long notes = await FieldAsync((_spring, "Notes", CustomFieldKind.Text));
        long points = await FieldAsync((_spring, "Points", CustomFieldKind.Number));
        long elsewhere = await FieldAsync((await _mona.CreateProjectAsync("Ideas", _art), "Other", CustomFieldKind.Text));
        long plain = await ViewAsync("Plain", new SavedViewSettings());
        long chosen = await ViewAsync("Chosen", new SavedViewSettings { HasTagsHidden = true, FieldIds = [points, notes, elsewhere, notes] });

        SavedViewSettings untouched = await SettingsOfAsync(plain);
        Assert.False(untouched.HasTagsHidden);
        Assert.Empty(untouched.FieldIds);
        SavedViewSettings read = await SettingsOfAsync(chosen);
        Assert.True(read.HasTagsHidden);
        Assert.Equal([notes, points], read.FieldIds);

        await _mona.Fields.SetFieldListingAsync(new FieldListingForm { FieldId = notes, IsListed = false }, Ct);

        Assert.Equal([points], (await SettingsOfAsync(chosen)).FieldIds);
        Assert.Equal([points], (await ReadAsync((_mona, ViewLayout.List), notes, points)).Fields.Select(field => field.Id));
    }

    [Fact]
    public async Task An_inbox_item_carries_the_tags_its_reader_sees_on_its_task()
    {
        long secret = await _mona.CreateProjectAsync("Secret", (_art, ItemVisibility.Private));
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = secret }, Ct);
        await TagAsync((_task, secret), "Codename");
        await TagAsync((_task, _spring), "Urgent");
        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = $"Ready to look at, [Omar](hasana:person/{_omar.Id})." }, Ct);

        InboxItemView item = Assert.Single(await _workspace.Server.Api<IInboxService>(_omar.Browser).GetItemsAsync(InboxQueue.Activity, Ct), told => told.TaskId == _task);

        Assert.Equal([Named("Urgent")], item.Tags.Select(tag => tag.Name));
    }

    [Fact]
    public async Task A_tag_or_value_changed_on_a_task_or_its_subtask_reaches_the_project_listing_it()
    {
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Head" }, Ct);
        long notes = await FieldAsync((_spring, "Notes", CustomFieldKind.Text));
        await TagAsync((_task, _spring), "Urgent");
        long urgent = Assert.Single(await _mona.Tags.GetProjectTagsAsync(_spring, Ct)).Id;
        ChangeSignal onProject = new();
        await using IAsyncDisposable watch = await _workspace.Server.ChangeFeed(_omar.Browser).WatchAsync(new LiveItem(LiveItemKind.Project, _spring), onProject.SignalAsync);

        await onProject.HearAsync(() => _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct));
        foreach (long task in new[] { _task, child })
        {
            await onProject.HearAsync(() => _mona.Tags.AddTagAsync(new AddTagForm { TaskId = task, TagId = urgent }, Ct));
            await onProject.HearAsync(() => SetAsync(new SetFieldValueForm { TaskId = task, FieldId = notes, Text = "Needs a villain" }));
            await onProject.HearAsync(() => SetAsync(new SetFieldValueForm { TaskId = task, FieldId = notes, Text = "Needs a hero" }));
            await onProject.HearAsync(() => SetAsync(new SetFieldValueForm { TaskId = task, FieldId = notes }));
        }
    }

    [Fact]
    public async Task A_changed_or_unlisted_tag_reaches_the_inboxes_and_the_projects_that_show_it_without_listing_it()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", (_art, ItemVisibility.Public));
        long bystander = await _mona.CreateProjectAsync("Archive", (_art, ItemVisibility.Public));
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        await TagAsync((_task, ideas), "Urgent");
        long urgent = Assert.Single(await _mona.Tags.GetProjectTagsAsync(ideas, Ct)).Id;
        await _workspace.Server.Api<ICommentService>(_mona.Browser).AddCommentAsync(new NewCommentForm { TaskId = _task, Body = $"Ready to look at, [Omar](hasana:person/{_omar.Id})." }, Ct);
        ChangeSignal onSpring = new();
        ChangeSignal onInbox = new();
        ChangeSignal onBystander = new();
        IChangeFeed feed = _workspace.Server.ChangeFeed(_omar.Browser);
        await using IAsyncDisposable springWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.ProjectTags, _spring), onSpring.SignalAsync);
        await using IAsyncDisposable inboxWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.Inbox, _omar.Id), onInbox.SignalAsync);
        await using IAsyncDisposable bystanderWatch = await feed.WatchAsync(new LiveItem(LiveItemKind.ProjectTags, bystander), onBystander.SignalAsync);

        foreach (Func<Task> change in new Func<Task>[]
                 {
                     () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = Named("Pressing"), Colour = TagColour.Red }, Ct),
                     () => _mona.Tags.EditTagAsync(new EditTagForm { TagId = urgent, Name = Named("Pressing"), Colour = TagColour.Blue }, Ct),
                     () => _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = ideas, TagId = urgent }, Ct),
                 })
        {
            await onInbox.DrainAsync();
            await onSpring.HearAsync(change);
            await onInbox.WaitAsync();
        }

        await onBystander.AssertNoneAsync();
    }

    private static TaskRow RowOf(ProjectDetail project, long taskId) => project.Sections.SelectMany(section => section.Tasks).Single(task => task.Id == taskId);

    private string Named(string tag) => $"{tag}{_suffix}";

    private Task TagAsync((long TaskId, long ProjectId) place, string name) =>
        _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = place.TaskId, OpenedFromProjectId = place.ProjectId, Name = Named(name) }, Ct);

    private Task<long> FieldAsync((long ProjectId, string Name, CustomFieldKind Kind) field, params string[] options) =>
        _mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = field.ProjectId, Name = field.Name, Kind = field.Kind, OptionNames = options }, Ct);

    private Task SetAsync(SetFieldValueForm form) => _mona.Fields.SetFieldValueAsync(form, Ct);

    private Task<ProjectDetail> ReadAsync((TestWorkspace.Member Reader, ViewLayout Layout) view, params long[] fieldIds) =>
        view.Reader.Projects.GetProjectAsync(new ProjectQuery { ProjectId = _spring, Layout = view.Layout, FieldIds = [.. fieldIds] }, Ct);

    private Task<long> ViewAsync(string name, SavedViewSettings settings) =>
        _workspace.Server.Api<ISavedViewService>(_mona.Browser).CreateViewAsync(new NewViewForm { Target = Spring, Name = name, Settings = settings }, Ct);

    private async Task<SavedViewSettings> SettingsOfAsync(long viewId) =>
        (await _workspace.Server.Api<ISavedViewService>(_mona.Browser).GetViewAsync(new ViewReference { Target = Spring, ViewId = viewId }, Ct)).View!.Settings;
}
