using Bunit;
using Hasana.Application.People;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Renders the Launch project's page with the browser stubbed and the clock at <see cref="DefaultServerAnswers.POSTED" />.</summary>
public abstract class ProjectPageContextBase : LocalisedContextBase
{
    /// <summary>The person the project's activity names.</summary>
    private protected static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    protected ProjectPageContextBase()
    {
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IChangeFeed>(new StubChangeFeed());
        Services.AddSingleton<TimeProvider>(new FakeTimeProvider(DefaultServerAnswers.POSTED));
    }

    private protected IRenderedComponent<ProjectPage> Show() =>
        Render<ProjectPage>(parameters => parameters.Add(project => project.ProjectId, DefaultServerAnswers.LAUNCH));
}
