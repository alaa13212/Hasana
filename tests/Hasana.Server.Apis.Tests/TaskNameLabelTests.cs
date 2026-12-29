using Hasana.Application.Activity;
using Hasana.Application.Tasks;
using Hasana.Application.TaskTemplates;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Server.Apis.Tests.Extensions;

namespace Hasana.Server.Apis.Tests;

public sealed class TaskNameLabelTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private ArtTeamCast _cast = null!;

    private TestWorkspace.Member Mona => _cast.Mona;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres);
        await AddDropdownAsync("Game", "Baloot", "Chess");
        await AddDropdownAsync("Severity", "Low", "Medium", "High");
        await Mona.Tags.CreateTagAsync(new NewProjectTagForm { ProjectId = _cast.ProjectId, Name = "Bug" }, Ct);
    }

    public async ValueTask DisposeAsync() => await _cast.DisposeAsync();

    [Fact]
    public async Task Brackets_in_a_new_tasks_name_fill_its_fields_and_tags_and_leave_the_name()
    {
        TaskDetail task = await QuickAddAsync("[baloot][Bug][ Medium ] Confusing win state for watchers");

        Assert.Equal("Confusing win state for watchers #Bug Game=Baloot Severity=Medium", Show(task));
    }

    [Fact]
    public async Task Every_way_a_person_names_a_task_reads_the_brackets()
    {
        long created = await Mona.Tasks.CreateTaskAsync(new NewTaskForm { ProjectId = _cast.ProjectId, Name = "[Bug] Wrong score" }, Ct);
        IReadOnlyList<long> pasted = await Mona.Tasks.QuickAddManyAsync(new QuickAddManyForm { ProjectId = _cast.ProjectId, Names = ["[Chess] Lost pawn", "[Low] Typo"] }, Ct);
        long subtask = await Mona.Tasks.AddSubtaskAsync(new NewSubtaskForm { ParentId = created, Name = "[High] Find the cause" }, Ct);
        TaskTemplateCast templates = new(_cast);
        long template = await templates.CreateAsync("Report");
        long fromTemplate = (await templates.Of(Mona).CreateTaskAsync(new TaskFromTemplateForm { TemplateId = template, Name = "[Bug][Low] Slow deal" }, Ct)).TaskId;

        Assert.Equal("Wrong score #Bug", Show(await ReadAsync(created)));
        Assert.Equal("Lost pawn Game=Chess", Show(await ReadAsync(pasted[0])));
        Assert.Equal("Typo Severity=Low", Show(await ReadAsync(pasted[1])));
        Assert.Equal("Find the cause Severity=High", Show(await ReadAsync(subtask)));
        Assert.Equal("Slow deal #Bug Severity=Low", Show(await ReadAsync(fromTemplate)));
        Assert.Equal("Find the cause", Assert.Single(await HistoryAsync(created), entry => entry.Kind == ActivityKind.SubtaskAdded).To);
    }

    [Fact]
    public async Task Renaming_replaces_the_value_a_field_has_and_records_the_name_without_the_brackets()
    {
        TaskDetail task = await QuickAddAsync("[Low] Wrong score");

        await RenameAsync(task.Id, "[High] Wrong total");
        await RenameAsync(task.Id, "[Bug] Wrong total");

        Assert.Equal("Wrong total #Bug Severity=High", Show(await ReadAsync(task.Id)));
        ActivityView renamed = Assert.Single(await HistoryAsync(task.Id), entry => entry.Kind == ActivityKind.Renamed);
        Assert.Equal(("Wrong score", "Wrong total"), (renamed.From, renamed.To));
    }

    [Fact]
    public async Task Brackets_that_match_nothing_or_leave_it_open_what_is_meant_stay_in_the_name()
    {
        await AddDropdownAsync("Priority", "High");
        TaskDetail plain = await QuickAddAsync("[WIP] Wrong score");
        TaskDetail ofTwoFields = await QuickAddAsync("[High] Wrong score");
        TaskDetail twice = await QuickAddAsync("[Low][Medium] Wrong score");
        TaskDetail nothingElse = await QuickAddAsync("[Bug]");

        Assert.Equal("[WIP] Wrong score", Show(plain));
        Assert.Equal("[High] Wrong score", Show(ofTwoFields));
        Assert.Equal("[Medium] Wrong score Severity=Low", Show(twice));
        Assert.Equal("[Bug]", Show(nothingElse));
    }

    [Fact]
    public async Task Only_what_the_tasks_own_project_lists_is_read()
    {
        long ideas = await Mona.CreateProjectAsync("Ideas", _cast.ArtId);

        TaskDetail task = await ReadAsync(await Mona.QuickAddAsync(ideas, "[Bug][Baloot] Wrong score"));

        Assert.Equal("[Bug][Baloot] Wrong score", Show(task));
    }

    /// <summary>The task's name, its tags and the option each field with one has.</summary>
    private static string Show(TaskDetail task) =>
        string.Join(' ', [task.Name, .. task.Tags.Select(tag => $"#{tag.Name}"), .. task.Fields.Where(field => field.OptionId is not null).Select(field => $"{field.Name}={field.Options.Single(option => option.Id == field.OptionId).Name}")]);

    private Task AddDropdownAsync(string name, params string[] options) =>
        Mona.Fields.CreateCustomFieldAsync(new NewCustomFieldForm { ProjectId = _cast.ProjectId, Name = name, Kind = CustomFieldKind.Dropdown, OptionNames = [.. options] }, Ct);

    private async Task<TaskDetail> QuickAddAsync(string name) => await ReadAsync(await Mona.QuickAddAsync(_cast.ProjectId, name));

    private Task RenameAsync(long taskId, string name) => Mona.Tasks.RenameTaskAsync(new TaskRenameForm { TaskId = taskId, Name = name }, Ct);

    private Task<TaskDetail> ReadAsync(long taskId) => Mona.Tasks.GetTaskAsync(taskId, Ct);

    private Task<IReadOnlyList<ActivityView>> HistoryAsync(long taskId) => _cast.Workspace.Server.Api<ITaskActivityService>(Mona.Browser).GetActivityAsync(taskId, Ct);
}
