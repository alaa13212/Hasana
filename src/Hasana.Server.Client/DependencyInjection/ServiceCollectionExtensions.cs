using Hasana.Application.LiveUpdates;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.Server.Client.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the interface's own services: localisation, browser storage, keys and clipboard, the language selection, the
    ///     browser's clock and time zone and its live updates.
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
        services.AddSingleton<IChangeFeed>(provider => new ChangeFeed(() => ConnectToLiveUpdates(provider.GetRequiredService<NavigationManager>()), provider.GetRequiredService<ILogger<ChangeFeed>>()));
        return services;
    }

    private static HubConnection ConnectToLiveUpdates(NavigationManager navigation) =>
        new HubConnectionBuilder().WithUrl(navigation.ToAbsoluteUri(LiveUpdateMessages.PATH)).WithAutomaticReconnect().Build();
}
