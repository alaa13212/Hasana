using Hasana.Demo;
using Hasana.Demo.Stores;

[assembly: HostingStartup(typeof(DemoStartup))]

namespace Hasana.Demo;

/// <summary>Runs the demo site, or asks a running one to back up, restore or reset its data.</summary>
internal static class DemoProgram
{
    private static async Task<int> Main(string[] args)
    {
        DemoSettings settings = DemoSettings.Read(new ConfigurationBuilder().AddJsonFile("appsettings.json", true).AddEnvironmentVariables().Build());
        if (await new DemoCommand(settings, Console.Out).RunAsync(args) is { } exitCode)
            return exitCode;

        using (ILoggerFactory loggers = LoggerFactory.Create(logging => logging.AddSimpleConsole(options => options.SingleLine = true).AddFilter("Microsoft", LogLevel.Warning)))
            await new DemoKeeper(settings, loggers).PrepareAsync(CancellationToken.None);

        return (int)typeof(Server.AssemblyMarker).Assembly.EntryPoint!.Invoke(null, [args])!;
    }
}
