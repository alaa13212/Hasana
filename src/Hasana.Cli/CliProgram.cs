using System.Diagnostics;
using System.Text;

namespace Hasana.Cli;

/// <summary>Starts the CLI on the person's computer.</summary>
internal static class CliProgram
{
    private static readonly CancellationTokenSource STOPPING = new();

    /// <summary>The folder that keeps the sign-in unless <see cref="CliHost.DIRECTORY_VARIABLE" /> names another.</summary>
    private static string OwnDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify), "hasana");

    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        Console.CancelKeyPress += OnCancel;
        using StreamReader input = new(Console.OpenStandardInput());
        CliHost host = new()
        {
            Output = Console.Out,
            Errors = Console.Error,
            Input = input,
            Directory = Environment.GetEnvironmentVariable(CliHost.DIRECTORY_VARIABLE) is { Length: > 0 } chosen ? chosen : OwnDirectory,
            NewHandler = () => new SocketsHttpHandler(),
            OpenBrowser = address => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(),
            Clock = TimeProvider.System,
        };
        int exitCode = await new CliApp(host).RunAsync(args, STOPPING.Token);
        Console.CancelKeyPress -= OnCancel;
        return exitCode;
    }

    private static void OnCancel(object? sender, ConsoleCancelEventArgs pressed)
    {
        pressed.Cancel = true;
        STOPPING.Cancel();
    }
}
