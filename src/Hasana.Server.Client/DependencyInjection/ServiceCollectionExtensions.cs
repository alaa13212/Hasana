using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Localisation;

namespace Hasana.Server.Client.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>Registers the interface's own services: localisation, browser storage and the language selection.</summary>
    public static IServiceCollection AddServerClient(this IServiceCollection services)
    {
        services.AddLocalization();
        services.AddSingleton<IBrowserStorage, BrowserStorage>();
        services.AddSingleton<IBrowserDocument, BrowserDocument>();
        services.AddSingleton<LanguageSelection>();
        return services;
    }
}
