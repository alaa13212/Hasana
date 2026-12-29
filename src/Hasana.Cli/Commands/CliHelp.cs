using System.Reflection;
using System.Text;

namespace Hasana.Cli.Commands;

/// <summary>What the CLI says of itself.</summary>
internal static class CliHelp
{
    public const string NO_BROWSER = "--no-browser";

    public const string LOGIN = $"""
                                Usage: hasana login <address> [{NO_BROWSER}]

                                Signs in to the Hasana at <address>, such as https://hasana.example.com. Your browser opens Hasana, where you allow
                                the CLI to read, to read and change, or to read, change and review, as you. With {NO_BROWSER} it only prints the
                                address to open, on this computer or another; when the browser then cannot open the page it is sent back to,
                                paste that page's address here.
                                """;

    public const string LOGOUT = """
                                 Usage: hasana logout

                                 Ends the connection of the CLI in Hasana and forgets the sign-in on this computer.
                                 """;

    public static string Version { get; } =
        typeof(CliHelp).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0];

    /// <summary>Every command, by the set its tool is in.</summary>
    public static string Overview(IReadOnlyList<ToolCommand> commands)
    {
        int width = commands.Max(command => command.Name.Length);
        StringBuilder text = new($"""
                                  Usage: hasana <command> [options]

                                  Sign-in
                                    {"login".PadRight(width)}  Sign in to a Hasana
                                    {"logout".PadRight(width)}  Sign out

                                  """);
        foreach (IGrouping<string, ToolCommand> set in commands.GroupBy(command => command.Tool.SetName))
        {
            text.Append('\n').Append(set.Key).Append('\n');
            foreach (ToolCommand command in set)
                text.Append("  ").Append(command.Name.PadRight(width)).Append("  ").Append(command.Tool.Title).Append('\n');
        }

        return text.Append("\nRead about a command with: hasana help <command>").ToString();
    }
}
