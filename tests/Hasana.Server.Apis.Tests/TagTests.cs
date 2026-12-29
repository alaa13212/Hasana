using Hasana.Application.Activity;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class TagTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly string _suffix = $"-{postgres.NextUniqueId()}";
    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _art;
    private long _spring;
    private long _task;
    private long _other;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Member));
        _spring = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_spring, "Sketch the hero");
        _other = await _mona.QuickAddAsync(_spring, "Ink the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_new_tag_added_from_a_task_goes_to_its_project_and_the_task_and_is_offered_only_to_tasks_of_that_project()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long elsewhere = await _mona.QuickAddAsync(ideas, "Name the villain");
        string heroArt = Tag("Hero art");

        Assert.Equal(new TagProject(_spring, "Spring release"), (await ChoicesAsync(_task)).NewTagProject);
        await AddNewAsync(_task, $" {heroArt} ");

        TagSummary tag = Assert.Single((await ReadAsync(_task)).Tags);
        Assert.Equal(heroArt, tag.Name);
        Assert.Equal([tag], (await ChoicesAsync(_other)).Offered);
        Assert.Empty((await ReadAsync(_other)).Tags);
        Assert.Empty((await ChoicesAsync(elsewhere)).Offered);
        Assert.Equal([heroArt], (await TagsOf(_spring)).Select(item => item.Name));
        Assert.Empty(await TagsOf(ideas));
    }

    [Fact]
    public async Task An_offered_tag_is_put_on_a_task_once_and_comes_off_while_the_project_keeps_it()
    {
        string urgentName = Tag("Urgent");
        await AddNewAsync(_task, urgentName);
        long urgent = Assert.Single(await TagsOf(_spring)).Id;

        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _other, TagId = urgent }, Ct);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _other, TagId = urgent }, Ct);
        await _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct);
        await _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct);

        Assert.Empty((await ReadAsync(_task)).Tags);
        Assert.Equal([urgentName], (await ReadAsync(_other)).Tags.Select(tag => tag.Name));
        Assert.Equal([urgentName], (await TagsOf(_spring)).Select(tag => tag.Name));
    }

    [Fact]
    public async Task Adding_a_name_the_workspace_has_lists_that_tag_with_its_colour_instead_of_making_a_second()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        long idea = await _mona.QuickAddAsync(ideas, "Name the villain");
        string urgentName = Tag("Urgent");
        await AddNewAsync(_task, Tag("Art"));
        await AddNewAsync(_task, urgentName);
        TagSummary urgent = (await ReadAsync(_task)).Tags[1];

        await AddNewAsync(idea, urgentName.ToUpperInvariant());

        Assert.Equal([urgent], (await ReadAsync(idea)).Tags);
        Assert.Equal([(urgent.Id, urgentName, urgent.Colour)], (await TagsOf(ideas)).Select(tag => (tag.Id, tag.Name, tag.Colour)));
    }

    [Fact]
    public async Task A_new_tag_gets_the_colour_its_project_s_tags_use_least()
    {
        TagColour[] colours = Enum.GetValues<TagColour>();
        for (int index = 0; index < colours.Length; index++)
            await CreateAsync(_spring, Tag($"Tag {index}"));

        Assert.Equal(colours, (await TagsOf(_spring)).Select(tag => tag.Colour));

        await CreateAsync(_spring, Tag("Tag 8"));
        ProjectTagView green = (await TagsOf(_spring)).Single(tag => tag.Colour == TagColour.Green);
        await _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = _spring, TagId = green.Id }, Ct);
        string ninth = Tag("Tag 9");
        await CreateAsync(_spring, ninth);

        Assert.Equal(TagColour.Green, (await TagsOf(_spring)).Single(tag => tag.Name == ninth).Colour);
    }

    [Fact]
    public async Task A_tag_is_hidden_while_no_home_lists_it_and_returns_with_the_listing_or_the_home()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        string themeName = Tag("Theme");
        await AddNewAsync((_task, ideas), themeName);
        long theme = Assert.Single(await TagsOf(ideas)).Id;

        await _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = ideas, TagId = theme }, Ct);
        await _mona.Tags.RemoveProjectTagAsync(new ProjectTagForm { ProjectId = ideas, TagId = theme }, Ct);

        Assert.Empty((await ReadAsync(_task)).Tags);
        Assert.DoesNotContain(await HistoryAsync(_mona, _task), entry => entry.Kind == ActivityKind.TagAdded);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = theme }, Ct));
        await CreateAsync(ideas, themeName.ToLowerInvariant());
        Assert.Equal([themeName], (await ReadAsync(_task)).Tags.Select(tag => tag.Name));
        Assert.Contains(await HistoryAsync(_mona, _task), entry => entry is { Kind: ActivityKind.TagAdded } && entry.To == themeName);

        await _mona.Homes.RemoveHomeAsync(new RemoveHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        Assert.Empty((await ReadAsync(_task)).Tags);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        Assert.Equal([themeName], (await ReadAsync(_task)).Tags.Select(tag => tag.Name));
    }

    [Fact]
    public async Task A_reader_sees_only_the_tags_that_a_home_they_can_read_lists()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ItemVisibility.Private));
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = secret }, Ct);
        string falcon = Tag("Falcon");
        string urgent = Tag("Urgent");
        await AddNewAsync((_task, secret), falcon);
        await AddNewAsync(_task, urgent);
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        Assert.Equal([urgent], (await omar.Tasks.GetTaskAsync(_task, Ct)).Tags.Select(tag => tag.Name));
        Assert.Equal([urgent], (await HistoryAsync(omar, _task)).Where(entry => entry.Kind == ActivityKind.TagAdded).Select(entry => entry.To));
        Assert.Equal([falcon, urgent], (await ReadAsync(_task)).Tags.Select(tag => tag.Name));
    }

    [Fact]
    public async Task An_assignee_who_reads_none_of_the_task_s_projects_sees_and_changes_none_of_its_tags()
    {
        long secret = await _mona.CreateProjectAsync("Secret sequel", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(secret, "Storyboard");
        string falconName = Tag("Falcon");
        await AddNewAsync(hidden, falconName);
        long falcon = Assert.Single(await TagsOf(secret)).Id;
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (engineering, TeamRole.Lead));
        await _mona.AssignTeamAsync(hidden, engineering);
        await omar.AcceptAsync(hidden, omar.Id);

        TaskTagChoices choices = await omar.Tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = hidden, OpenedFromProjectId = secret }, Ct);

        Assert.Empty((await omar.Tasks.GetTaskAsync(hidden, Ct)).Tags);
        Assert.Empty(choices.Offered);
        Assert.Null(choices.NewTagProject);
        Assert.DoesNotContain(await HistoryAsync(omar, hidden), entry => entry.Kind == ActivityKind.TagAdded);
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => omar.Tags.AddTagAsync(new AddTagForm { TaskId = hidden, TagId = falcon }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => omar.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = hidden, TagId = falcon }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed,
            () => omar.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = hidden, OpenedFromProjectId = secret, Name = falconName }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownProject, () => omar.Tags.GetProjectTagsAsync(secret, Ct));
    }

    [Fact]
    public async Task An_assignee_who_cannot_change_the_project_picks_its_tags_but_adds_no_new_one()
    {
        string urgentName = Tag("Urgent");
        await AddNewAsync(_other, urgentName);
        long urgent = Assert.Single(await TagsOf(_spring)).Id;
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member omar = await _workspace.AddPersonToAsync("Omar Haddad", (engineering, TeamRole.Lead));
        await _mona.AssignTeamAsync(_task, engineering);
        await omar.AcceptAsync(_task, omar.Id);

        await omar.Tags.AddTagAsync(new AddTagForm { TaskId = _task, TagId = urgent }, Ct);

        TaskTagChoices choices = await omar.Tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = _task }, Ct);
        Assert.Null(choices.NewTagProject);
        Assert.Equal([urgentName], (await omar.Tasks.GetTaskAsync(_task, Ct)).Tags.Select(tag => tag.Name));
    }

    [Fact]
    public async Task A_new_tag_goes_to_the_project_the_task_was_opened_from_when_the_person_may_change_it_else_to_the_owning_one()
    {
        long engineering = await _workspace.CreateTeamAsync("Engineering");
        TestWorkspace.Member lina = await _workspace.AddPersonToAsync("Lina Haddad", (engineering, TeamRole.Member));
        long tools = await lina.CreateProjectAsync("Tools", engineering);
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        await lina.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = tools }, Ct);
        string theme = Tag("Theme");
        string urgent = Tag("Urgent");

        Assert.Equal("Ideas", (await ChoicesAsync(_task, ideas)).NewTagProject!.Name);
        Assert.Equal("Spring release", (await ChoicesAsync(_task, tools)).NewTagProject!.Name);
        await AddNewAsync((_task, ideas), theme);
        await AddNewAsync((_task, tools), urgent);

        Assert.Equal([theme], (await TagsOf(ideas)).Select(tag => tag.Name));
        Assert.Equal([urgent], (await TagsOf(_spring)).Select(tag => tag.Name));
        Assert.Empty(await TagsOf(tools));
    }

    [Fact]
    public async Task A_subtask_at_any_depth_offers_its_top_level_task_s_tags_and_carries_its_own()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        await _mona.Homes.AddHomeAsync(new AddHomeForm { TaskId = _task, ProjectId = ideas }, Ct);
        string theme = Tag("Theme");
        string urgent = Tag("Urgent");
        await CreateAsync(ideas, theme);
        await CreateAsync(_spring, urgent);
        long child = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = _task, Name = "Head" }, Ct);
        long grandchild = await _mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = child, Name = "Eyes" }, Ct);

        TaskTagChoices choices = await ChoicesAsync(grandchild);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = grandchild, TagId = choices.Offered[0].Id }, Ct);

        Assert.Equal([theme, urgent], choices.Offered.Select(tag => tag.Name));
        Assert.Equal(_spring, choices.NewTagProject!.Id);
        Assert.Equal([theme], (await ReadAsync(grandchild)).Tags.Select(tag => tag.Name));
        Assert.Empty((await ReadAsync(_task)).Tags);
    }

    [Fact]
    public async Task Two_requests_at_once_for_one_new_name_make_one_tag()
    {
        long ideas = await _mona.CreateProjectAsync("Ideas", _art);
        for (int round = 0; round < 10; round++)
        {
            string name = Tag($"Tag {round}");

            await Task.WhenAll(AddNewAsync(_task, name), AddNewAsync(_other, name.ToUpperInvariant()), CreateAsync(ideas, name), AddNewAsync(_task, name));

            ProjectTagView tag = (await TagsOf(_spring)).Single(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
            Assert.Contains((await TagsOf(ideas)), item => item.Id == tag.Id);
        }

        Assert.Equal(10, (await ReadAsync(_task)).Tags.Count);
        Assert.Equal(10, (await ReadAsync(_other)).Tags.Count);
    }

    [Fact]
    public async Task Tagging_is_refused_for_a_blank_or_overlong_name_an_unknown_task_or_tag_and_someone_who_cannot_change_the_task()
    {
        string urgentName = Tag("Urgent");
        await AddNewAsync(_task, urgentName);
        long urgent = Assert.Single(await TagsOf(_spring)).Id;
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => AddNewAsync(_task, "  "));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => AddNewAsync(_task, new string('x', 201)));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => AddNewAsync(TestWorkspace.UNKNOWN_ID, urgentName));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, TagId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = TestWorkspace.UNKNOWN_ID }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = _task }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tags.AddTagAsync(new AddTagForm { TaskId = _task, TagId = urgent }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = _task, Name = Tag("Mine") }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct));
        Assert.Equal([urgentName], (await omar.Tasks.GetTaskAsync(_task, Ct)).Tags.Select(tag => tag.Name));
    }

    private string Tag(string name) => $"{name}{_suffix}";

    private Task AddNewAsync(long taskId, string name) =>
        _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = taskId, Name = name }, Ct);

    private Task AddNewAsync((long TaskId, long OpenedFrom) place, string name) =>
        _mona.Tags.AddNewTagAsync(new NewTaskTagForm { TaskId = place.TaskId, OpenedFromProjectId = place.OpenedFrom, Name = name }, Ct);

    private Task CreateAsync(long projectId, string name) => _mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = projectId, Name = name }, Ct);

    private Task<TaskTagChoices> ChoicesAsync(long taskId, long? openedFrom = null) =>
        _mona.Tags.GetTaskTagChoicesAsync(new TaskTagQuery { TaskId = taskId, OpenedFromProjectId = openedFrom }, Ct);

    private Task<IReadOnlyList<ProjectTagView>> TagsOf(long projectId) => _mona.Tags.GetProjectTagsAsync(projectId, Ct);

    private Task<TaskDetail> ReadAsync(long taskId) => _mona.Tasks.GetTaskAsync(taskId, Ct);

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(TestWorkspace.Member member, long taskId) =>
        _workspace.Server.Api<ITaskActivityService>(member.Browser).GetActivityAsync(taskId, Ct);
}
