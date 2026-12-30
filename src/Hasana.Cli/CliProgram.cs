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
            Width = ReadWidth(),
            Directory = Environment.GetEnvironmentVariable(CliHost.DIRECTORY_VARIABLE) is { Length: > 0 } chosen ? chosen : OwnDirectory,
            NewHandler = () => new SocketsHttpHandler(),
            OpenBrowser = address => Process.Start(new ProcessStartInfo(address) { UseShellExecute = true })?.Dispose(),
            Clock = TimeProvider.System,
        };
        int exitCode = await new CliApp(host).RunAsync(args, STOPPING.Token);
        Console.CancelKeyPress -= OnCancel;
        return exitCode;
    }

    /// <summary>The width of the terminal, or <see cref="CliHost.DEFAULT_WIDTH" /> when it does not say or the output goes elsewhere.</summary>
    private static int ReadWidth()
    {
        try
        {
            return !Console.IsOutputRedirected && Console.WindowWidth is > 0 and int width ? width : CliHost.DEFAULT_WIDTH;
        }
        catch (Exception exception) when (exception is IOException or PlatformNotSupportedException)
        {
            return CliHost.DEFAULT_WIDTH;
        }
    }

    private static void OnCancel(object? sender, ConsoleCancelEventArgs pressed)
    {
        pressed.Cancel = true;
        STOPPING.Cancel();
    }
}
