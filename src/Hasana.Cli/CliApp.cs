using System.Text.Encodings.Web;
using System.Text.Json;
using Hasana.Application.Agents.Tools;
using Hasana.Cli.Commands;
using Hasana.Cli.Extensions;
using Hasana.Cli.SignIn;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;

namespace Hasana.Cli;

/// <summary>Runs one command: signing in or out, or one <see cref="AgentTool" />.</summary>
internal sealed class CliApp(CliHost host)
{
    private const string LOGIN = "login";
    private const string LOGOUT = "logout";

    private static readonly string[] HELP = ["help", "--help", "-h"];

    private static readonly JsonSerializerOptions READABLE = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly IReadOnlyList<ToolCommand> COMMANDS = [.. AgentTool.All.Select(tool => new ToolCommand(tool))];

    private readonly SignInKeeper _keeper = new(host);

    /// <summary>Runs the command <paramref name="args" /> name; its exit code.</summary>
    public async Task<int> RunAsync(string[] args, CancellationToken cancellationToken)
    {
        try
        {
            await RunCommandAsync(args, cancellationToken);
            return 0;
        }
        catch (CliException stopped)
        {
            return Fail(stopped.Message, stopped.ExitCode);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return Fail("Stopped.");
        }
        catch (Exception exception) when (exception is HttpRequestException or McpException or IOException or UnauthorizedAccessException or OperationCanceledException)
        {
            return Fail(exception.Message);
        }
    }

    private static ToolCommand CommandNamed(string name) =>
        COMMANDS.FirstOrDefault(command => command.Name == name.Replace('_', '-'))
        ?? throw new CliException($"There is no command '{name}'. List them with: hasana help", CliException.MISUSED);

    private Task RunCommandAsync(string[] args, CancellationToken cancellationToken)
    {
        if (args is [] or ["--version"])
            return args.Length == 0 ? HelpAsync(CliHelp.Overview(COMMANDS)) : host.Output.WriteLineAsync(CliHelp.Version);

        string[] rest = args[1..];
        if (HELP.Contains(args[0]))
            return HelpAsync(rest is [{ } name, ..] ? HelpOn(name) : CliHelp.Overview(COMMANDS));

        if (rest.Any(argument => argument is "--help" or "-h"))
            return HelpAsync(HelpOn(args[0]));

        return args[0] switch
        {
            LOGIN => LoginAsync(rest, cancellationToken),
            LOGOUT when rest is [] => _keeper.EndAsync(cancellationToken),
            LOGOUT => throw new CliException(CliHelp.LOGOUT, CliException.MISUSED),
            _ => CallAsync(CommandNamed(args[0]), rest, cancellationToken),
        };
    }

    private Task HelpAsync(string help) => host.Output.WriteLineAsync(help.WrappedAt(host.Width));

    private static string HelpOn(string name) => name switch
    {
        LOGIN => CliHelp.LOGIN,
        LOGOUT => CliHelp.LOGOUT,
        _ => CommandNamed(name).Help,
    };

    private Task LoginAsync(string[] args, CancellationToken cancellationToken)
    {
        bool canOpenBrowser = !args.Contains(CliHelp.NO_BROWSER);
        return args.Where(argument => argument != CliHelp.NO_BROWSER).ToArray() is [{ } address] && !address.StartsWith('-')
            ? new BrowserSignIn(host, _keeper).RunAsync(address, canOpenBrowser, cancellationToken)
            : throw new CliException(CliHelp.LOGIN, CliException.MISUSED);
    }

    private async Task CallAsync(ToolCommand command, string[] args, CancellationToken cancellationToken)
    {
        CallToolResult result = await new ToolCaller(host, _keeper).CallAsync(command.Tool, command.Read(args, host.Input), cancellationToken);
        string text = string.Join('\n', result.Content.OfType<TextContentBlock>().Select(block => block.Text));
        if (result.IsError == true)
            throw new CliException(text);

        if (result.StructuredContent is { } answer)
            text = JsonSerializer.Serialize(answer, READABLE);
        if (text.Length > 0)
            await host.Output.WriteLineAsync(text.Printable());
    }

    private int Fail(string message, int exitCode = CliException.FAILED)
    {
        host.Errors.WriteLine(message.Printable());
        return exitCode;
    }
}
