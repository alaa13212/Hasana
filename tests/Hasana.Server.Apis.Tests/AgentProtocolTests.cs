using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Agents.Tools;
using Hasana.Application.Comments;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Domain.Agents;
using Hasana.Server.Apis.Tests.Extensions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace Hasana.Server.Apis.Tests;

/// <summary>What the MCP server tells every agent of itself, its tools, a wrong argument and a refusal.</summary>
public sealed class AgentProtocolTests(PostgresContainer postgres) : IAsyncLifetime
{
    private const string BROKEN = "The profile is broken.";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly ServerLog _log = new(LogLevel.Error);
    private ArtTeamCast _cast = null!;
    private McpClient _agent = null!;

    public async ValueTask InitializeAsync()
    {
        _cast = await ArtTeamCast.StartAsync(postgres, builder => builder.ConfigureTestServices(services => services.AddSingleton<ILoggerProvider>(_log)));
        _agent = await OpenAsync(AgentAccess.ReadAndChange);
    }

    public async ValueTask DisposeAsync()
    {
        await _agent.DisposeAsync();
        await _cast.DisposeAsync();
        _log.Dispose();
    }

    [Fact]
    public void The_server_introduces_itself_with_its_name_version_and_instructions()
    {
        Assert.Equal(("Hasana", "Hasana"), (_agent.ServerInfo?.Name, _agent.ServerInfo?.Title));
        Assert.StartsWith("0.0.0-dev", _agent.ServerInfo?.Version);
        Assert.All(["whoami", "hasana:person/12", "Refused:", "access"], word => Assert.Contains(word, _agent.ServerInstructions!));
    }

    [Fact]
    public async Task Whoami_gives_the_connected_persons_id() =>
        Assert.Equal((_cast.Mona.Id, "Mona Al-Saud"), await PersonAsync());

    [Theory]
    [InlineData(AgentAccess.ReadOnly)]
    [InlineData(AgentAccess.ReadAndChange)]
    [InlineData(AgentAccess.ReadChangeAndReview)]
    public async Task A_connection_lists_the_tools_its_access_allows_without_schemas_of_their_answers(AgentAccess access)
    {
        await using McpClient agent = await OpenAsync(access);

        IList<McpClientTool> tools = await agent.ListToolsAsync(cancellationToken: Ct);

        Assert.Equal(AgentTool.All.Where(tool => tool.Access <= access).Select(tool => tool.Name).Order(), tools.Select(tool => tool.Name).Order());
        Assert.All(tools, tool => Assert.Null(tool.ProtocolTool.OutputSchema));
        Assert.All(tools, tool => Assert.False(string.IsNullOrEmpty(tool.Description) || string.IsNullOrEmpty(tool.Title)));
        Assert.All(tools, tool => Assert.Equal(AgentTool.All.Single(known => known.Name == tool.Name).Access == AgentAccess.ReadOnly, tool.ProtocolTool.Annotations?.ReadOnlyHint == true));
        Assert.Equal(_cast.Mona.Id, (await agent.ReadAsync<WhoamiResult>("whoami", new { })).Person.Id);
    }

    [Fact]
    public async Task No_text_of_a_tool_writes_a_refusal_in_another_form_or_shows_a_value_the_tool_works_out()
    {
        await using McpClient agent = await OpenAsync(AgentAccess.ReadChangeAndReview);
        Dictionary<string, string> texts = (await agent.ListToolsAsync(cancellationToken: Ct)).ToDictionary(tool => tool.Name, tool => tool.Description + tool.JsonSchema.GetRawText());
        string[] hyphenated = [.. Enum.GetNames<Refusal>().Select(JsonNamingPolicy.KebabCaseLower.ConvertName).Where(code => code.Contains('-'))];

        Assert.All(texts, tool => Assert.DoesNotContain(hyphenated, code => tool.Value.Contains(code, StringComparison.Ordinal)));
        Assert.DoesNotContain("\"measure\"", texts["get_workload"]);
        Assert.DoesNotContain("deciderId ", texts["list_decisions"]);
    }

    [Theory]
    [InlineData("get_task", "{}", "taskId: required, a whole number.")]
    [InlineData("get_task", """{"taskId":"abc"}""", "taskId: takes a whole number.")]
    [InlineData("get_task", """{"taskId":1.5}""", "taskId: takes a whole number.")]
    [InlineData("get_task", """{"taskId":null}""", "taskId: takes a whole number.")]
    [InlineData("get_task", """{"taskID":1}""", "taskId: required, a whole number. The tool has no argument taskID.")]
    [InlineData("list_my_tasks", "{}", "mine: required, an object with query, cursor.")]
    [InlineData("search", """{"search":{"query":"a","kind":"Bogus"}}""", "search.kind: takes one of Task, Project, Team, Person, RecordedDecision, Goal, Form.")]
    [InlineData("change_dates", """{"dates":{"taskId":1,"due":{"date":"tomorrow"}}}""", "dates.due.date: takes a date as yyyy-MM-dd.")]
    [InlineData("undo_date_change", """{"undoToken":"later"}""", "undoToken: takes a UUID.")]
    [InlineData("post_status_update", """{"statusUpdate":{"projectId":1,"value":"Bogus","title":"a"}}""", "statusUpdate.value: takes one of OnTrack, AtRisk, OffTrack, OnHold, Complete, Dropped.")]
    [InlineData("decline_intake", """{"taskIds":[1,"x"],"reason":"No"}""", "taskIds[1]: takes a whole number.")]
    [InlineData("decline_intake", """{"taskIds":5,"reason":"No"}""", "taskIds: takes a list, each a whole number.")]
    [InlineData("set_completed", """{"isCompleted":"maybe","taskId":1}""", "isCompleted: takes true or false.")]
    [InlineData("create_task", """{"task":"Water"}""", "task: takes an object with projectId, name")]
    public async Task A_wrong_argument_is_named_with_what_it_takes_and_logs_no_error(string tool, string arguments, string expected)
    {
        CallToolResult answer = await CallAsync(tool, arguments);

        Assert.True(answer.IsError);
        Assert.StartsWith($"Wrong argument {expected}", McpClientCalls.TextOf(answer));
        Assert.False(_log.Has(tool));
    }

    [Fact]
    public async Task A_failure_inside_a_tool_answers_the_general_sentence_and_is_logged()
    {
        await using ArtTeamCast broken = await ArtTeamCast.StartAsync(postgres, builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<ILoggerProvider>(_log).AddScoped<IAgentProfileService, BrokenProfile>()));
        await using McpClient agent = await broken.Workspace.Server.Agents.OpenMcpAsync((await broken.Workspace.Server.Agents.ConnectAsync(broken.Mona.Browser, AgentAccess.ReadOnly)).AccessToken);

        CallToolResult answer = await agent.CallToolAsync("whoami", cancellationToken: Ct);

        Assert.True(answer.IsError);
        Assert.Equal("An error occurred invoking 'whoami'.", McpClientCalls.TextOf(answer));
        Assert.True(_log.Has(BROKEN));
    }

    [Fact]
    public async Task A_refusal_gives_its_code_then_its_sentence_in_English()
    {
        CallToolResult one = await CallAsync("get_task", """{"taskId":999999}""");
        CallToolResult several = await CallAsync("set_completed", """{"isCompleted":true,"taskIds":[999999]}""");

        Assert.StartsWith("Refused: UnknownTask. This task no longer exists. Reload the page.", McpClientCalls.TextOf(one));
        Assert.EndsWith("999999: UnknownTask. This task no longer exists. Reload the page.", McpClientCalls.TextOf(several));
        Assert.StartsWith("Refused: SelectionRefused. ", McpClientCalls.TextOf(several));
    }

    [Fact]
    public async Task A_busy_task_is_read_to_the_end_by_its_cursors()
    {
        const int count = 120;
        long task = await _cast.Mona.QuickAddAsync(_cast.ProjectId, "Sketch the hero");
        ICommentService comments = _cast.Workspace.Server.Api<ICommentService>(_cast.Mona.Browser);
        for (int number = 1; number <= count; number++)
            await comments.AddCommentAsync(new NewCommentForm { TaskId = task, Body = $"Comment {number}" }, Ct);
        long section = await _cast.Workspace.Server.Api<ISubtaskSectionService>(_cast.Mona.Browser).AddSectionAsync(new NewSubtaskSectionForm { TaskId = task, Name = "Later" }, Ct);
        await _agent.CallOkAsync("create_subtasks", new { subtasks = new { parentId = task, names = Enumerable.Range(1, 70).Select(number => $"Subtask {number}") } });
        await _agent.CallOkAsync("create_subtasks", new { subtasks = new { parentId = task, sectionId = section, names = Enumerable.Range(71, 50).Select(number => $"Subtask {number}") } });

        List<AgentTask> pages = [];
        for (string? cursor = null; pages.Count == 0 || cursor is not null; cursor = pages[^1].Comments.NextCursor)
        {
            pages.Add(await _agent.ReadAsync<AgentTask>("get_task", new { taskId = task, commentsCursor = cursor, subtasksCursor = cursor }));
            Assert.Equal(pages[^1].Comments.NextCursor, pages[^1].Subtasks.NextCursor);
        }

        Assert.Equal([50, 50, 20], pages.Select(page => page.Comments.Items.Count));
        Assert.All(pages, page => Assert.Equal((count, count), (page.Comments.Total, page.Subtasks.Total)));
        Assert.Equal(Enumerable.Range(1, count).Reverse().Select(number => $"Comment {number}"), pages.SelectMany(page => page.Comments.Items).Select(comment => comment.Body));
        Assert.Equal(Enumerable.Range(1, count).Select(number => $"Subtask {number}"), pages.SelectMany(page => page.Subtasks.Sections).SelectMany(part => part.Tasks).Select(row => row.Name));
        Assert.All(pages, page => Assert.Equal([(null, 70), ("Later", 50)], page.Subtasks.Sections.Select(part => (part.Name, part.Total))));
        await _agent.AssertRefusedAsync(Refusal.InvalidAgentPage, ("get_task", McpClientCalls.Args(new { taskId = task, commentsCursor = "last" })));
    }

    private async Task<(long, string)> PersonAsync()
    {
        AgentProfile person = (await _agent.ReadAsync<WhoamiResult>("whoami", new { })).Person;
        return (person.Id, person.Name);
    }

    private async Task<CallToolResult> CallAsync(string tool, string arguments) =>
        await _agent.CallToolAsync(tool, JsonSerializer.Deserialize<Dictionary<string, object?>>(arguments)!, cancellationToken: Ct);

    private async Task<McpClient> OpenAsync(AgentAccess access) =>
        await _cast.Workspace.Server.Agents.OpenMcpAsync((await _cast.Workspace.Server.Agents.ConnectAsync(_cast.Mona.Browser, access)).AccessToken);

    private sealed class BrokenProfile : IAgentProfileService
    {
        public Task<AgentProfile> GetAsync(CancellationToken cancellationToken) => throw new JsonException(BROKEN);
    }
}
