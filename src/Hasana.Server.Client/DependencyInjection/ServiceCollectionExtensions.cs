using Hasana.Application.LiveUpdates;
using Hasana.RemoteService;
using Hasana.Server.Client.GoalEdits;
using Hasana.Server.Client.ProjectEdits;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.Formatting;
using Hasana.Server.Client.Branding;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Calendar;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Navigation;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Palette;
using Hasana.Server.Client.Pictures;
using Hasana.Server.Client.Reading;
using Hasana.Server.Client.Selecting;
using Hasana.Server.Client.Shortcuts;
using Hasana.Server.Client.Triage;
using Hasana.Server.Client.Undo;
using Hasana.Server.Client.Uploads;
using Hasana.Server.Client.Viewing;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace Hasana.Server.Client.DependencyInjection;

public static class ServiceCollectionExtensions
{
    /// <summary>
    ///     Registers the interface's own services: localisation, browser storage, keys and clipboard, Shortcuts, the Selection, the language selection, the
    ///     browser's clock and time zone, the organisation's calendar and the live updates.
    /// </summary>
    public static IServiceCollection AddServerClient(this IServiceCollection services)
    {
        services.AddLocalization();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IBrowserStorage, BrowserStorage>();
        services.AddSingleton<PublicFormDrafts>();
        services.AddSingleton<IBrowserDocument, BrowserDocument>();
        services.AddSingleton<IBrowserKeyboard, BrowserKeyboard>();
        services.AddSingleton<IBrowserSearchBox, BrowserSearchBox>();
        services.AddSingleton<IBrowserShortcuts, BrowserShortcuts>();
        services.AddScoped<IShortcuts, ShortcutState>();
        services.AddScoped<IQuickTaskActions, QuickTaskActions>();
        services.AddSingleton<IBrowserSelecting, BrowserSelecting>();
        services.AddScoped<ISelection, SelectionState>();
        services.AddSingleton<IBrowserTextArea, BrowserTextArea>();
        services.AddSingleton<IBrowserElements, BrowserElements>();
        services.AddSingleton<IBrowserDragging, BrowserDragging>();
        services.AddSingleton<IBrowserClipboard, BrowserClipboard>();
        services.AddSingleton<IBrowserPush, BrowserPush>();
        services.AddScoped<IBrowserFiles, BrowserFiles>();
        services.AddScoped<ITaskUploads, TaskUploads>();
        services.AddSingleton<IBrowserRobotCheck, BrowserRobotCheck>();
        services.AddSingleton<IBrowserViewer, BrowserViewer>();
        services.AddScoped<IViewerRequests, ViewerRequests>();
        services.AddSingleton<IFormatter, Formatter>();
        services.AddScoped<IPins, Pins>();
        services.AddScoped<IOfferedForms, OfferedForms>();
        services.AddScoped<IRuleUseLookup, RuleUseLookup>();
        services.AddScoped<IRecentItems, RecentItems>();
        services.AddScoped<IFilterChoiceMemory, FilterChoiceMemory>();
        services.AddScoped<IPageInView, PageInView>();
        services.AddScoped<IPaneWidth, PaneWidth>();
        services.AddScoped<IDailyRoutineGuide, DailyRoutineGuide>();
        services.AddScoped<IPaletteActions, PaletteActions>();
        services.AddSingleton<ISigningOut, SigningOut>();
        services.AddScoped<ISignOut, SignOut>();
        services.AddSingleton<IConnection, Connection>();
        services.AddSingleton<IBrowserCopies, BrowserCopies>();
        services.AddSingleton<IBrowserOffline, BrowserOffline>();
        services.AddSingleton<IDeviceCopies, DeviceCopies>();
        services.AddScoped<IWrittenTexts, WrittenTexts>();
        services.AddScoped<IUnsentTexts, UnsentTexts>();
        services.AddScoped<IMyTaskCopies, MyTaskCopies>();
        services.AddScoped<IDeviceStore, DeviceStore>();
        services.AddScoped(provider => new EarlyAnswers(ActivatorUtilities.CreateInstance<RemoteServiceInvoker>(provider), provider.GetRequiredService<TimeProvider>()));
        services.AddScoped<IEarlyAnswers>(provider => provider.GetRequiredService<EarlyAnswers>());
        services.AddScoped<IFirstReads, FirstReads>();
        services.AddScoped<ITaskPaneOpening, TaskPaneOpening>();
        services.AddScoped<IPageReads, PageReads>();
        services.AddScoped<IPageCardReads, PageCardReads>();
        services.AddScoped<IReadingAhead, ReadingAhead>();
        services.AddScoped<IRemoteServiceInvoker>(provider =>
        {
            TimeProvider clock = provider.GetRequiredService<TimeProvider>();
            RecentAnswers recent = new(new CopiedReads(provider.GetRequiredService<EarlyAnswers>(), provider.GetRequiredService<IConnection>(), provider.GetRequiredService<IDeviceCopies>(), clock), clock);
            provider.GetRequiredService<IChangeFeed>().Heard += recent.OutdateAtChange;
            return recent;
        });
        services.AddScoped<IShownBefore, ShownBefore>();
        services.AddScoped<IKnownNames, KnownNames>();
        services.AddSingleton<IBrowserBranding, BrowserBranding>();
        services.AddSingleton<IBrowserAppearance, BrowserAppearance>();
        services.AddSingleton<IInboxCount, InboxCount>();
        services.AddSingleton<IBrowserCelebrations, BrowserCelebrations>();
        services.AddSingleton<IBrowserPictureCrop, BrowserPictureCrop>();
        services.AddScoped<IPersonPictureAddresses, PersonPictureAddresses>();
        services.AddScoped<IBrandingState, BrandingState>();
        services.AddScoped<IOrganisationCalendar, OrganisationCalendar>();
        services.AddCascadingValue(provider => provider.GetRequiredService<IOrganisationCalendar>().Cascade);
        services.AddSingleton<IPendingAgentRequest, PendingAgentRequest>();
        services.AddSingleton<LanguageSelection>();
        services.AddScoped<IUndoOffers, UndoOffers>();
        services.AddScoped<IUndoableDependencies, UndoableDependencies>();
        services.AddScoped<IUndoableDates, UndoableDates>();
        services.AddScoped<IProjectEditor, ProjectEditor>();
        services.AddScoped<IGoalEditor, GoalEditor>();
        services.AddScoped<IUndoableAssignments, UndoableAssignments>();
        services.AddScoped<IUndoableCopies, UndoableCopies>();
        services.AddScoped<ITriage, IntakeTriaging>();
        services.AddSingleton<IChangeFeed>(provider =>
        {
            NavigationManager navigation = provider.GetRequiredService<NavigationManager>();
            IDeviceCopies copies = provider.GetRequiredService<IDeviceCopies>();
            ISigningOut signingOut = provider.GetRequiredService<ISigningOut>();
            Uri hubUrl = navigation.ToAbsoluteUri(LiveUpdateMessages.PATH);
            return new ChangeFeed(hubUrl, () => ConnectToLiveUpdates(hubUrl), () => _ = navigation.LeaveEndedSessionAsync(copies, signingOut), provider.GetRequiredService<IConnection>(), provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<ChangeFeed>>());
        });
        return services;
    }

    /// <summary>Wraps every logger registered so far in a <see cref="ConnectionLossLoggerProvider" />.</summary>
    public static IServiceCollection SoftenConnectionLosses(this IServiceCollection services)
    {
        foreach (ServiceDescriptor registered in services.Where(service => service.ServiceType == typeof(ILoggerProvider)).ToList())
        {
            if (registered.ImplementationInstance is not ILoggerProvider provider)
                continue;

            services.Remove(registered);
            services.AddSingleton<ILoggerProvider>(new ConnectionLossLoggerProvider(provider));
        }

        return services;
    }

    private static HubConnection ConnectToLiveUpdates(Uri hubUrl) =>
        new HubConnectionBuilder().WithUrl(hubUrl).Build();
}
