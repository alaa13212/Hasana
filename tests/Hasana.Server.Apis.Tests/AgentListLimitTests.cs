using Hasana.Application.Portfolios;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>How many entries the lists of an agent's call take, and what a call holds before it is refused.</summary>
public sealed class AgentListLimitTests(PostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TimeSpan ANSWER_LIMIT = TimeSpan.FromSeconds(20);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private TestWorkspace _workspace = null!;
    private TestWorkspace.Member _mona = null!;
    private TestWorkspace.Member _huda = null!;
    private long _art;
    private long _project;
    private long _task;

    public async ValueTask InitializeAsync()
    {
        _workspace = await TestWorkspace.StartAloneAsync(postgres);
        _art = await _workspace.CreateTeamAsync("Art");
        _mona = await _workspace.AddPersonToAsync("Mona Al-Saud", (_art, TeamRole.Lead));
        _huda = await _workspace.AddPersonToAsync("Huda Nasser", (await _workspace.CreateTeamAsync("Engineering"), TeamRole.Member));
        _project = await _mona.CreateProjectAsync("Spring release", _art);
        _task = await _mona.QuickAddAsync(_project, "Sketch the hero");
    }

    public async ValueTask DisposeAsync() => await _workspace.DisposeAsync();

    [Fact]
    public async Task A_call_with_a_list_past_its_limit_is_refused_by_name_before_it_waits_for_a_held_task_or_portfolio()
    {
        long portfolio = await _workspace.Server.Api<IPortfolioService>(_mona.Browser).CreatePortfolioAsync(new NewPortfolioForm { Name = "Launches", TeamId = _art }, Ct);
        await using McpClient agent = await OpenAsync(_mona);
        long[] ids = Many(101, _ => _task);
        object[] files = Many<object>(101, index => new { name = $"{index}.txt", contentBase64 = "aGk=" });
        object[] links = Many<object>(101, index => new { url = $"https://example.com/{index}" });
        object[] dependencies = Many<object>(31, _ => new { otherTaskId = _task });
        object[] fields = Many<object>(101, _ => new { fieldId = 1 });
        object[] itemFields = Many<object>(101, _ => new { itemId = 1, fieldId = 1 });
        string[] names = Many(101, index => $"Name {index}");
        string[] weekdays = Many(101, _ => "Monday");
        (string Tool, string List, int Max, object Arguments)[] calls =
        [
            ("create_task", "files", 100, new { task = new { projectId = _project, name = "New", files } }),
            ("create_task", "links", 100, new { task = new { projectId = _project, name = "New", links } }),
            ("create_task", "weekdays", 100, new { task = new { projectId = _project, name = "New", dueDate = "2026-10-01", repeat = new { kind = "Weekly", weekdays } } }),
            ("create_subtasks", "names", 100, new { subtasks = new { parentId = _task, names } }),
            ("update_task", "addTags", 100, new { update = new { taskId = _task, addTags = names } }),
            ("update_task", "removeTags", 100, new { update = new { taskId = _task, removeTags = names } }),
            ("update_task", "fields", 100, new { update = new { taskId = _task, fields } }),
            ("update_task", "addRelatedTaskIds", 100, new { update = new { taskId = _task, addRelatedTaskIds = ids } }),
            ("update_task", "removeRelatedLinkIds", 100, new { update = new { taskId = _task, removeRelatedLinkIds = ids } }),
            ("update_task", "weekdays", 100, new { update = new { taskId = _task, repeat = new { kind = "Weekly", weekdays } } }),
            ("update_task", "taskIds", 100, new { update = new { taskIds = ids, addTags = new[] { "Fresh" } } }),
            ("update_task", "addTags", 10, new { update = new { taskIds = new[] { _task }, addTags = names[..11] } }),
            ("update_task", "removeTags", 10, new { update = new { taskIds = new[] { _task }, removeTags = names[..11] } }),
            ("update_task", "fields", 10, new { update = new { taskIds = new[] { _task }, fields = fields[..11] } }),
            ("change_dates", "taskIds", 100, new { dates = new { taskIds = ids, due = new { date = "2026-12-20" } } }),
            ("set_completed", "taskIds", 100, new { taskIds = ids, isCompleted = true }),
            ("change_dependencies", "add", 30, new { change = new { taskId = _task, add = dependencies } }),
            ("change_dependencies", "remove", 30, new { change = new { taskId = _task, remove = dependencies } }),
            ("change_expected_deliverables", "items", 20, new { change = new { taskId = _task, items = Many<object>(21, _ => new { name = "Hero" }) } }),
            ("change_expected_deliverables", "removeIds", 20, new { change = new { taskId = _task, removeIds = ids[..21] } }),
            ("request_approval", "items", 20, new { request = new { taskId = _task, items = Many<object>(21, _ => new { expectedId = 1 }) } }),
            ("request_approval", "files", 100, new { request = new { taskId = _task, items = new[] { new { expectedId = 1, files } } } }),
            ("add_comment", "files", 100, new { comment = new { taskId = _task, files } }),
            ("add_comment", "links", 100, new { comment = new { taskId = _task, links } }),
            ("add_comment", "filesAndLinks", 100, new { comment = new { taskId = _task, files = files[..50], links = links[..51] } }),
            ("add_attachments", "files", 100, new { attachments = new { taskId = _task, files } }),
            ("add_attachments", "links", 100, new { attachments = new { taskId = _task, links } }),
            ("add_wizard_round", "personIds", 200, new { round = new { taskId = _task, name = "round.json", content = "{}", personIds = Many(201, _ => _mona.Id) } }),
            ("answer_wizard_round", "answers", 100, new { answers = new { attachmentId = 1, answers = Many<object>(101, _ => new { questionId = "a", choice = "A" }) } }),
            ("send_form", "answers", 100, new { form = new { key = Guid.Empty, version = 1, answers = Many<object>(101, index => new { questionId = index }) } }),
            ("send_form", "files", 100, new { form = new { key = Guid.Empty, version = 1, answers = new[] { new { questionId = 1, files } } } }),
            ("send_form", "links", 100, new { form = new { key = Guid.Empty, version = 1, answers = new[] { new { questionId = 1, links } } } }),
            ("send_form", "optionIds", 100, new { form = new { key = Guid.Empty, version = 1, answers = new[] { new { questionId = 1, optionIds = ids } } } }),
            ("update_portfolio", "addedProjectIds", 100, new { change = new { portfolioId = portfolio, addedProjectIds = ids } }),
            ("update_portfolio", "removedProjectIds", 100, new { change = new { portfolioId = portfolio, removedProjectIds = ids } }),
            ("update_portfolio", "addedPortfolioIds", 100, new { change = new { portfolioId = portfolio, addedPortfolioIds = ids } }),
            ("update_portfolio", "removedPortfolioIds", 100, new { change = new { portfolioId = portfolio, removedPortfolioIds = ids } }),
            ("update_portfolio", "fieldValues", 100, new { change = new { portfolioId = portfolio }, fieldValues = itemFields }),
        ];

        await using HasanaDbContext rival = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks FOR UPDATE; SELECT 1 FROM projects FOR UPDATE; SELECT 1 FROM portfolios FOR UPDATE", Ct);
        List<string> answers = [];
        foreach ((string tool, _, _, object arguments) in calls)
            answers.Add($"{tool}: {await AnswerAsync(agent, (tool, arguments))}");

        Assert.Equal(calls.Select(call => $"{call.Tool}: Refused: AgentListTooLong. {call.List} takes at most {call.Max} entries. Nothing was changed."), answers);
    }

    [Fact]
    public async Task A_call_with_as_many_entries_as_a_list_takes_is_done()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long waiting = await _mona.QuickAddAsync(_project, "Ink the hero");

        await agent.CallOkAsync("create_subtasks", new { subtasks = new { parentId = _task, names = Many(100, index => $"Step {index}") } });
        long[] steps = (await _mona.Tasks.GetTaskAsync(_task, Ct)).SubtaskSections.SelectMany(section => section.Tasks).Select(row => row.Id).ToArray();
        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, add = steps.Take(30).Select(id => new { otherTaskId = id }) } });

        Assert.Equal(100, steps.Length);
        Assert.Equal(30, (await _mona.Tasks.GetTaskAsync(waiting, Ct)).Dependencies.BlockingTasks.Count);
    }

    [Fact]
    public async Task A_dependency_named_twice_in_a_call_is_added_and_removed_once_with_the_type_named_last()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long waiting = await _mona.QuickAddAsync(_project, "Ink the hero");

        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, add = new object[] { new { otherTaskId = _task }, new { otherTaskId = _task }, new { otherTaskId = _task, type = "StartToStart" } } } });
        DependencyView added = Assert.Single((await _mona.Tasks.GetTaskAsync(waiting, Ct)).Dependencies.BlockingTasks);
        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, remove = new object[] { new { otherTaskId = _task }, new { otherTaskId = _task, type = "StartToStart" } } } });

        Assert.Equal(DependencyType.StartToStart, added.Type);
        Assert.Empty((await _mona.Tasks.GetTaskAsync(waiting, Ct)).Dependencies.BlockingTasks);
        await using HasanaDbContext db = _workspace.OpenDatabase();
        Assert.Equal([ActivityKind.BlockingTaskAdded, ActivityKind.BlockingTaskRemoved],
            await db.TaskActivities.Where(entry => entry.TaskId == waiting && (entry.Kind == ActivityKind.BlockingTaskAdded || entry.Kind == ActivityKind.BlockingTaskRemoved))
                .OrderBy(entry => entry.Id).Select(entry => entry.Kind).ToListAsync(Ct));
    }

    [Fact]
    public async Task Changing_dependencies_never_waits_for_a_task_the_person_may_not_read_and_answers_as_if_there_were_none()
    {
        long hiddenProject = await _mona.CreateProjectAsync("Reorganisation", (_art, ItemVisibility.Private));
        long hidden = await _mona.QuickAddAsync(hiddenProject, "Merge teams");
        await using McpClient agent = await OpenAsync(_huda);

        await using HasanaDbContext rival = _workspace.OpenDatabase();
        await using IDbContextTransaction held = await rival.Database.BeginTransactionAsync(Ct);
        await rival.Database.ExecuteSqlAsync($"SELECT 1 FROM tasks WHERE id = {hidden} FOR UPDATE", Ct);
        string[] answers =
        [
            await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = _task, add = new[] { new { otherTaskId = hidden } } } })),
            await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = _task, remove = new[] { new { otherTaskId = hidden } } } })),
            await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = hidden, add = new[] { new { otherTaskId = _task } } } })),
            await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = _task, add = new[] { new { otherTaskId = long.MaxValue } } } })),
        ];

        Assert.All(answers, answer => Assert.Equal($"Refused: {Refusal.UnknownTask}.", answer));
    }

    [Fact]
    public async Task The_links_of_one_call_count_together_towards_the_limit_of_a_task_and_never_make_a_circle()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long waiting = await _mona.QuickAddAsync(_project, "Ink the hero");
        await agent.CallOkAsync("create_subtasks", new { subtasks = new { parentId = _task, names = Many(31, index => $"Step {index}") } });
        long[] steps = (await _mona.Tasks.GetTaskAsync(_task, Ct)).SubtaskSections.SelectMany(section => section.Tasks).Select(row => row.Id).ToArray();
        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, add = new[] { new { otherTaskId = steps[0] } } } });

        string pastLimit = await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = waiting, add = steps.Skip(1).Select(id => new { otherTaskId = id }) } }));
        string circle = await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = waiting, add = new object[] { new { otherTaskId = _task }, new { otherTaskId = _task, direction = "Blocking" } } } }));

        Assert.Equal(("Refused: DependencyLimitReached.", "Refused: DependencyCycle."), (pastLimit, circle));
        Assert.Equal([steps[0]], (await _mona.Tasks.GetTaskAsync(waiting, Ct)).Dependencies.BlockingTasks.Select(link => link.TaskId!.Value));
    }

    [Fact]
    public async Task The_links_of_one_call_never_make_a_circle_through_those_that_exist()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long[] chain = [await _mona.QuickAddAsync(_project, "Ink"), await _mona.QuickAddAsync(_project, "Colour"), await _mona.QuickAddAsync(_project, "Letter")];
        for (int index = 1; index < chain.Length; index++)
            await agent.CallOkAsync("change_dependencies", new { change = new { taskId = chain[index], add = new[] { new { otherTaskId = chain[index - 1] } } } });

        string circle = await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = _task, add = new object[] { new { otherTaskId = chain[0], direction = "Blocking" }, new { otherTaskId = chain[2] } } } }));
        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = _task, add = new object[] { new { otherTaskId = chain[2], direction = "Blocking" }, new { otherTaskId = chain[0] } } } });

        Assert.Equal("Refused: DependencyCycle.", circle);
        TaskDependencies added = (await _mona.Tasks.GetTaskAsync(_task, Ct)).Dependencies;
        Assert.Equal((chain[0], chain[2]), (Assert.Single(added.BlockingTasks).TaskId!.Value, Assert.Single(added.BlockedTasks).TaskId!.Value));
    }

    [Fact]
    public async Task A_link_to_another_task_with_the_most_dependencies_is_refused_with_the_others_of_its_call()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long waiting = await _mona.QuickAddAsync(_project, "Ink the hero");
        await agent.CallOkAsync("create_subtasks", new { subtasks = new { parentId = _task, names = Many(31, index => $"Step {index}") } });
        long[] steps = (await _mona.Tasks.GetTaskAsync(_task, Ct)).SubtaskSections.SelectMany(section => section.Tasks).Select(row => row.Id).ToArray();
        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, add = steps.Take(30).Select(id => new { otherTaskId = id }) } });

        string pastLimit = await AnswerAsync(agent, ("change_dependencies", new { change = new { taskId = steps[30], add = new[] { new { otherTaskId = steps[0] }, new { otherTaskId = waiting } } } }));

        Assert.Equal("Refused: DependencyLimitReached.", pastLimit);
        Assert.Empty((await _mona.Tasks.GetTaskAsync(steps[30], Ct)).Dependencies.BlockingTasks);
    }

    [Fact]
    public async Task A_dependency_removed_and_added_in_one_call_stays()
    {
        await using McpClient agent = await OpenAsync(_mona);
        long waiting = await _mona.QuickAddAsync(_project, "Ink the hero");
        object[] link = [new { otherTaskId = _task }];
        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, add = link } });

        await agent.CallOkAsync("change_dependencies", new { change = new { taskId = waiting, remove = link, add = link } });

        Assert.Single((await _mona.Tasks.GetTaskAsync(waiting, Ct)).Dependencies.BlockingTasks);
    }

    private async Task<McpClient> OpenAsync(TestWorkspace.Member person) =>
        await _workspace.Server.Agents.OpenMcpAsync((await _workspace.Server.Agents.ConnectAsync(person.Browser)).AccessToken);

    /// <summary>What <paramref name="call" /> is answered, without waiting for a row someone else holds.</summary>
    private static async Task<string> AnswerAsync(McpClient agent, (string Tool, object Arguments) call)
    {
        CallToolResult result = await agent.CallToolAsync(call.Tool, McpClientCalls.Args(call.Arguments), cancellationToken: Ct).AsTask().WaitAsync(ANSWER_LIMIT, Ct);
        return McpClientCalls.CodesOf(result);
    }

    private static T[] Many<T>(int count, Func<int, T> entry) => Enumerable.Range(1, count).Select(entry).ToArray();
}
