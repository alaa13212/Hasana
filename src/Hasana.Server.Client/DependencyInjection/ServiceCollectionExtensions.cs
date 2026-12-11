using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Localisation;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.Server.Client.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the interface's own services: localisation, browser storage, keys and clipboard, the language selection and the
    ///     browser's clock and time zone.
    /// </summary>
    public static IServiceCollection AddServerClient(this IServiceCollection services)
    {
        services.AddLocalization();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IBrowserStorage, BrowserStorage>();
        services.AddSingleton<IBrowserDocument, BrowserDocument>();
        services.AddSingleton<IBrowserKeyboard, BrowserKeyboard>();
        services.AddSingleton<IBrowserTextArea, BrowserTextArea>();
        services.AddSingleton<IBrowserElements, BrowserElements>();
        services.AddSingleton<IBrowserClipboard, BrowserClipboard>();
        services.AddSingleton<LanguageSelection>();
        return services;
    }
}
