using Bunit;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Starts each test of what is asked before a task starts or completes with the browser that task panes, lists and boards need.</summary>
public abstract class StatusWarningTestsBase : LocalisedContextBase
{
    protected StatusWarningTestsBase()
    {
        ComponentFactories.AddStub<ProjectFields>();
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton(TimeProvider.System);
    }
}
