using Hasana.Application.Filtering;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Renders the Launch project's page for a layout that places tasks by their dates, with the ids of the tasks a test gives it.</summary>
public abstract class DatedTasksContextBase : ProjectPageContextBase
{
    protected const long SKETCH = 20;
    protected const long PAINT = 21;
    protected const long UNDATED = 22;
    protected const long LATE_TASK = 23;
    protected const long DONE_TASK = 24;
    protected const long BETA = 30;
    protected const long KICK_OFF = 31;
    protected const long SIGN_OFF = 32;

    /// <summary>The id of a Named view of the project.</summary>
    protected const long VIEW = 9;

    private protected StubBrowserElements Elements { get; } = new();

    private protected StubChangeFeed Feed { get; } = new();

    private protected NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    protected DatedTasksContextBase()
    {
        Services.AddSingleton<IBrowserElements>(Elements);
        Services.AddSingleton<IChangeFeed>(Feed);
        Server.Answer<ITaskFilterService, FilterChoices>(service => service.GetChoicesAsync(default, default), new FilterChoices([], [], [], [], [], [], [], null));
    }
}
