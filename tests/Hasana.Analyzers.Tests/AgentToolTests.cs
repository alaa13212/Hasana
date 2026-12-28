namespace Hasana.Analyzers.Tests;

/// <summary>That a tool only the MCP server or only the CLI would have does not compile.</summary>
public sealed class AgentToolTests
{
    private const string APPLICATION = """
        namespace Hasana.Application.Agents.Tools
        {
            public sealed class AgentToolAttribute : System.Attribute { }
            public interface IAgentTaskTools
            {
                [AgentTool] [System.ComponentModel.Description("Gets a task.")] void Get();
                METHOD
            }
            public interface IAgentToolSets { IAgentTaskTools Tasks { get; } }
        }
        """;

    private const string MCP = """
        namespace ModelContextProtocol.Server
        {
            public sealed class McpServerToolAttribute : System.Attribute { }
            public abstract class McpServerTool { public static McpServerTool Create(System.Delegate method) => null; }
            public static class Builder { public static object WithTools<T>(this object builder) => builder; public static object WithTools(this object builder, McpServerTool[] tools) => builder; }
        }
        """;

    private static readonly string[] TOOL_IDS = ["HSN0032", "HSN0033", "HSN0034"];

    [Fact]
    public async Task Tools_of_the_sets_raise_nothing() => Assert.Empty(await InApplicationAsync(string.Empty));

    [Theory]
    [InlineData("void Delete();")]
    [InlineData("[AgentTool] void Delete();")]
    [InlineData("""[System.ComponentModel.Description("Deletes a task.")] void Delete();""")]
    public async Task A_method_of_a_set_that_is_no_whole_tool_is_reported(string method) => Assert.Equal(["HSN0033"], await InApplicationAsync(method));

    [Fact]
    public async Task A_set_the_tool_sets_do_not_name_is_reported()
    {
        string[] ids = await AnalyzerRun.IdsAboveAsync(
            ("Hasana.Application", APPLICATION.Replace("METHOD", string.Empty)),
            ("Hasana.Upper", "interface IMore { [Hasana.Application.Agents.Tools.AgentTool] void Delete(); }"));

        Assert.Contains("HSN0032", ids);
    }

    [Theory]
    [InlineData("class A { [McpServerTool] public void Delete() { } }")]
    [InlineData("class A { object M() => McpServerTool.Create(() => { }); }")]
    [InlineData("class A { object M(object builder) => builder.WithTools<A>(); }")]
    [InlineData("abstract class DeleteBase : McpServerTool { }")]
    public async Task A_tool_given_to_the_mcp_server_alone_is_reported(string source) => Assert.Equal(["HSN0032"], await AboveMcpAsync("Hasana.Server.Apis", source));

    [Fact]
    public async Task The_type_that_makes_the_tools_of_the_sets_may_make_them() =>
        Assert.Empty(await AboveMcpAsync("Hasana.Server.Apis", "static class McpTools { static object M(object builder) => builder.WithTools([McpServerTool.Create(() => { })]); }"));

    [Fact]
    public async Task Tests_may_have_tools_of_their_own() => Assert.Empty(await AboveMcpAsync("Hasana.Server.Apis.Tests", "class A { [McpServerTool] public void Delete() { } }"));

    [Theory]
    [InlineData("Hasana.Cli", "class DeleteCommand { object M() => new System.Net.Http.HttpClient(); }", new[] { "HSN0034" })]
    [InlineData("Hasana.Cli", "class DeleteCommand { object M(System.Net.Http.HttpClient http) => http.DeleteAsync(string.Empty); }", new[] { "HSN0034" })]
    [InlineData("Hasana.Cli", "class ToolCaller { object M() => new System.Net.Http.HttpClient(); }", new string[0])]
    [InlineData("Hasana.Server", "class A { object M() => new System.Net.Http.HttpClient(); }", new string[0])]
    public async Task The_cli_reaches_hasana_only_through_tools(string assembly, string source, string[] expected) =>
        Assert.Equal(expected, await AnalyzerRun.IdsInAsync(assembly, ($"Sample/{source.Split(' ')[1]}.cs", source)));

    /// <summary>The ids about tools that the sets raise with <paramref name="method" /> added to one.</summary>
    private static async Task<string[]> InApplicationAsync(string method)
    {
        string[] ids = await AnalyzerRun.IdsInAsync("Hasana.Application", ("Sample/AgentToolAttribute.cs", APPLICATION.Replace("METHOD", method)));
        return [.. ids.Where(TOOL_IDS.Contains)];
    }

    /// <summary>The ids about tools that <paramref name="source" /> raises in <paramref name="assembly" />, which references the MCP server.</summary>
    private static async Task<string[]> AboveMcpAsync(string assembly, string source)
    {
        string[] ids = await AnalyzerRun.IdsAboveAsync(("ModelContextProtocol", MCP), (assembly, $"using ModelContextProtocol.Server; {source}"));
        return [.. ids.Where(TOOL_IDS.Contains)];
    }
}
