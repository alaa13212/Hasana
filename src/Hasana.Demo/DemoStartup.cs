using Hasana.Demo.Site;

namespace Hasana.Demo;

/// <summary>Adds the demo site's own pages in front of the server it runs.</summary>
internal sealed class DemoStartup : IHostingStartup
{
    public void Configure(IWebHostBuilder builder) => builder.ConfigureServices((context, services) =>
    {
        services.AddSingleton(DemoSettings.Read(context.Configuration));
        services.AddSingleton<IStartupFilter, DemoSite>();
        services.AddHostedService<DemoRequestWatcher>();
    });
}
