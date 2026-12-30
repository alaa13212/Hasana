using System.Reflection;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Hasana.Server.Apis.Agents;

/// <summary>What the MCP server says of itself to a client that connects.</summary>
internal static class McpIntroduction
{
    private const string NAME = "Hasana";

    private const string INSTRUCTIONS =
        "Hasana holds an organisation's tasks and projects. You act as the person who connected you, and only as they could. " +
        "Take ids from the tools that read, such as search and list_tasks, and never guess one; whoami gives the person's own as person.id. " +
        "In Markdown, Mentions are links such as [Huda](hasana:person/12), and those mentioned are told. " +
        "An answer that starts with \"Refused:\" names the reason and explains it: mend the call or tell the person, and do not send it again as it was. " +
        "One that starts with \"Wrong argument\" names the argument to mend. " +
        "The access the person gave this connection, to read, to read and change, or to read, change and review, limits the tools you are given; only they can give more, by connecting again.";

    private static readonly string VERSION =
        typeof(McpIntroduction).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    public static void Configure(McpServerOptions options)
    {
        options.ServerInfo = new Implementation { Name = NAME, Title = NAME, Version = VERSION };
        options.ServerInstructions = INSTRUCTIONS;
    }
}
