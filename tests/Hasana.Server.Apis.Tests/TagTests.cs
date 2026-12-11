using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Teams;

namespace Hasana.Server.Apis.Tests;

public sealed class TagTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private long _task;
    private long _other;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAsync(postgres);
        long art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (art, TeamRole.Member));
        long project = await _mona.CreateProjectAsync("Spring release", art);
        _task = await _mona.QuickAddAsync(project, "Sketch the hero");
        _other = await _mona.QuickAddAsync(project, "Ink the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task Tagging_a_task_creates_the_tag_when_it_is_new_and_reuses_it_for_the_same_name_in_any_case()
    {
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = " Hero art " }, Ct);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _other, Name = "HERO ART" }, Ct);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "hero art" }, Ct);

        TagSummary tag = Assert.Single(await _mona.Tags.GetTagsAsync(Ct));
        Assert.Equal("Hero art", tag.Name);
        Assert.Equal([tag], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Tags);
        Assert.Equal([tag], (await _mona.Tasks.GetTaskAsync(_other, Ct)).Tags);
    }

    [Fact]
    public async Task A_tag_comes_off_a_task_and_stays_for_the_others_and_for_the_workspace()
    {
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "Urgent" }, Ct);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _other, Name = "Urgent" }, Ct);
        long urgent = Assert.Single(await _mona.Tags.GetTagsAsync(Ct)).Id;

        await _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct);
        await _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct);

        Assert.Empty((await _mona.Tasks.GetTaskAsync(_task, Ct)).Tags);
        Assert.Equal(["Urgent"], (await _mona.Tasks.GetTaskAsync(_other, Ct)).Tags.Select(tag => tag.Name));
        Assert.Equal(["Urgent"], (await _mona.Tags.GetTagsAsync(Ct)).Select(tag => tag.Name));
    }

    [Fact]
    public async Task Tags_are_listed_by_name_and_a_task_lists_its_own_by_name()
    {
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "Zebra" }, Ct);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "apple" }, Ct);
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _other, Name = "Mango" }, Ct);

        Assert.Equal(["apple", "Mango", "Zebra"], (await _mona.Tags.GetTagsAsync(Ct)).Select(tag => tag.Name));
        Assert.Equal(["apple", "Zebra"], (await _mona.Tasks.GetTaskAsync(_task, Ct)).Tags.Select(tag => tag.Name));
    }

    [Fact]
    public async Task Tagging_is_refused_for_a_blank_or_overlong_name_an_unknown_task_or_tag_and_someone_who_cannot_change_the_task()
    {
        await _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "Urgent" }, Ct);
        long urgent = Assert.Single(await _mona.Tags.GetTagsAsync(Ct)).Id;
        TestWorkspace.Member omar = await _workspace.AddPersonAsync("Omar Haddad");

        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "  " }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.MissingTagName, () => _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = new string('x', 201) }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTask, () => _mona.Tags.AddTagAsync(new AddTagForm { TaskId = _task + 100, Name = "Urgent" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.UnknownTag, () => _mona.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent + 100 }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tags.AddTagAsync(new AddTagForm { TaskId = _task, Name = "Mine" }, Ct));
        await TestWorkspace.AssertRefusedAsync(Refusal.ProjectChangeNotAllowed, () => omar.Tags.RemoveTagAsync(new RemoveTagForm { TaskId = _task, TagId = urgent }, Ct));
        Assert.Equal(["Urgent"], (await omar.Tasks.GetTaskAsync(_task, Ct)).Tags.Select(tag => tag.Name));
    }
}
