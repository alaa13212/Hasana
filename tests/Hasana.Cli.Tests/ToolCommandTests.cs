using System.Text.Json.Nodes;
using Hasana.Application.Agents.Tools;
using Hasana.Cli.Commands;

namespace Hasana.Cli.Tests;

/// <summary>How the command line of a tool becomes the arguments the tool takes.</summary>
public sealed class ToolCommandTests : IDisposable
{
    public static TheoryData<string> Names => [.. AgentTool.All.Select(tool => tool.Name)];

    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("hasana-cli-");

    public void Dispose() => _directory.Delete(recursive: true);

    [Fact]
    public void No_two_tools_share_a_name() => Assert.Equal(AgentTool.All.Count, AgentTool.All.Select(tool => tool.Name).Distinct().Count());

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_tool_explains_each_option_once(string name)
    {
        string help = Command(name).Help;

        string[] options = [.. help.Split('\n').Where(line => line.StartsWith("  --", StringComparison.Ordinal)).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0])];
        Assert.StartsWith($"Usage: hasana {name.Replace('_', '-')}", help);
        Assert.Equal(options.Distinct(), options);
        Assert.DoesNotContain("\n      \n", $"{help}\n");
        Assert.Equal(AgentTool.All.Single(tool => tool.Name == name).Arguments.Any(), options.Length > 0);
    }

    [Theory]
    [InlineData("create_subtasks", "1 A B C", """{"subtasks":{"parentId":1,"names":["A","B","C"]}}""")]
    [InlineData("claim_intake", "1 2027-01-15", """{"taskIds":[1],"dueDate":"2027-01-15"}""")]
    [InlineData("get_task", "12", """{"taskId":12}""")]
    [InlineData("get_task", "--task-id=12", """{"taskId":12}""")]
    [InlineData("whoami", "", "{}")]
    [InlineData("list_my_tasks", "", """{"mine":{}}""")]
    [InlineData("set_completed", "--is-completed --task-ids 1 --task-ids 2", """{"isCompleted":true,"taskIds":[1,2]}""")]
    [InlineData("set_completed", "false --task-id 1", """{"isCompleted":false,"taskId":1}""")]
    [InlineData("create_task", "5 Water --due-date 2027-01-15 --is-milestone", """{"task":{"projectId":5,"name":"Water","dueDate":"2027-01-15","isMilestone":true}}""")]
    [InlineData("create_task", "5 Water --links https://a.example/?b=c", """{"task":{"projectId":5,"name":"Water","links":[{"url":"https://a.example/?b=c"}]}}""")]
    [InlineData("create_project", "--team-id 1 --name=--x --kind backlog", """{"project":{"teamId":1,"name":"--x","kind":"Backlog"}}""")]
    [InlineData("change_dates", """--task-id 1 --due {"date":"2027-01-15"}""", """{"dates":{"taskId":1,"due":{"date":"2027-01-15"}}}""")]
    [InlineData("update_portfolio", """--portfolio-id 1 --field-values [{"itemId":2,"fieldId":3,"number":1.5}]""", """{"change":{"portfolioId":1},"fieldValues":[{"itemId":2,"fieldId":3,"number":1.5}]}""")]
    [InlineData("list_inbox", "snoozed --cursor 50", """{"part":"Snoozed","cursor":"50"}""")]
    [InlineData("snooze_inbox", """--rows {"itemId":4,"isGroup":true} --period oneday""", """{"rows":[{"itemId":4,"isGroup":true}],"period":"OneDay"}""")]
    [InlineData("archive_inbox", """--rows {"itemId":4,"isGroup":true} --rows {"itemId":5,"isGroup":false}""", """{"rows":[{"itemId":4,"isGroup":true},{"itemId":5,"isGroup":false}]}""")]
    [InlineData("claim_intake", "--task-ids 1 --task-ids 2 --due-date 2027-01-15", """{"taskIds":[1,2],"dueDate":"2027-01-15"}""")]
    [InlineData("decline_intake", "--task-ids 1 --reason Later", """{"taskIds":[1],"reason":"Later"}""")]
    [InlineData("create_task", "5 @@huda", """{"task":{"projectId":5,"name":"@huda"}}""")]
    [InlineData("create_task", "5 @-", """{"task":{"projectId":5,"name":"from the input"}}""")]
    public void Options_become_the_arguments_of_the_tool(string name, string line, string expected)
    {
        JsonObject arguments = Read(name, line.Split(' ', StringSplitOptions.RemoveEmptyEntries));

        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(expected), arguments), arguments.ToJsonString());
    }

    [Theory]
    [InlineData("get_task", "", "Give --task-id.")]
    [InlineData("post_status_update", "", "Give --project-id.")]
    [InlineData("post_status_update", "1 OnTrack", "Give --title.")]
    [InlineData("get_workload", "", "Give --scope.")]
    [InlineData("list_decisions", "", "Give --project-id.")]
    [InlineData("record_decision", "1 Flat", "Give --decided-on.")]
    [InlineData("update_portfolio", "", "Give --portfolio-id.")]
    [InlineData("get_task", "twelve", "'twelve' is not a whole number.")]
    [InlineData("get_task", "1 2", "'2' belongs to no option.")]
    [InlineData("get_task", "--task-id 1 --task-id 2", "Give --task-id once.")]
    [InlineData("get_task", "--task-id", "Give --task-id a value")]
    [InlineData("get_task", "--id 1", "There is no option --id.")]
    [InlineData("list_goals", "--scope Everyone", "is none of Organisation, Team, Mine")]
    [InlineData("change_dates", "--due tomorrow", "--due:")]
    [InlineData("create_task", "5 @missing.txt", "--name:")]
    public void A_command_line_written_wrong_says_what_is_wrong(string name, string line, string expected)
    {
        CliException wrong = Assert.Throws<CliException>(() => Read(name, line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

        Assert.Contains(expected, wrong.Message);
        Assert.Equal(CliException.MISUSED, wrong.ExitCode);
    }

    [Fact]
    public void Files_are_attached_by_their_path_and_texts_read_from_theirs()
    {
        string file = Path.Combine(_directory.FullName, "notes.md");
        File.WriteAllText(file, "شكراً");

        JsonObject task = Read("create_task", ["5", "Water", "--files", file, "--description", $"@{file}"])["task"]!.AsObject();

        JsonNode attached = Assert.Single(task["files"]!.AsArray())!;
        Assert.Equal("notes.md", (string?)attached["name"]);
        Assert.Equal(File.ReadAllBytes(file), Convert.FromBase64String((string)attached["contentBase64"]!));
        Assert.Equal("شكراً", (string?)task["description"]);
    }

    [Theory]
    [InlineData("help", "create-task")]
    [InlineData("set-completed", "--help")]
    [InlineData("help", "login")]
    public async Task Help_wraps_to_the_terminals_width(params string[] args)
    {
        string narrow = await PrintAsync(60, args);
        string wide = await PrintAsync(int.MaxValue, args);

        Assert.All(narrow.Split('\n').Where(line => line.Trim().Contains(' ')), line => Assert.InRange(line.Length, 1, 60));
        Assert.Contains(wide.Split('\n'), line => line.Length > 100);
        Assert.Equal(WordsOf(wide), WordsOf(narrow));
    }

    private static string[] WordsOf(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    private async Task<string> PrintAsync(int width, string[] args)
    {
        await using StringWriter output = new() { NewLine = "\n" };
        CliHost host = new()
        {
            Output = output,
            Errors = TextWriter.Null,
            Input = TextReader.Null,
            Width = width,
            Directory = _directory.FullName,
            NewHandler = () => throw new InvalidOperationException(),
            OpenBrowser = _ => { },
            Clock = TimeProvider.System,
        };
        Assert.Equal(0, await new CliApp(host).RunAsync(args, TestContext.Current.CancellationToken));
        return output.ToString();
    }

    private static ToolCommand Command(string name) => new(AgentTool.All.Single(tool => tool.Name == name));

    private static JsonObject Read(string name, string[] args) => Command(name).Read(args, new StringReader("from the input"));
}
