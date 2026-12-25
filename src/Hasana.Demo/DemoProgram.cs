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
        if (args is [{ } name, ..] && Enum.TryParse(name, true, out DemoActionKind kind))
        {
            await new DemoRequests(settings).AskAsync(new DemoAction(kind, args.ElementAtOrDefault(1) ?? string.Empty), CancellationToken.None);
            Console.WriteLine($"Asked for {kind}. The site restarts to do it; follow its log.");
            return 0;
        }

        using (ILoggerFactory loggers = LoggerFactory.Create(logging => logging.AddSimpleConsole(options => options.SingleLine = true).AddFilter("Microsoft", LogLevel.Warning)))
            await new DemoKeeper(settings, loggers).PrepareAsync(CancellationToken.None);

        return (int)typeof(Server.AssemblyMarker).Assembly.EntryPoint!.Invoke(null, [args])!;
    }
}
