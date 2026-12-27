using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

/// <summary>Renders the Launch project's page with the browser stubbed and the clock at <see cref="DefaultServerAnswers.POSTED" />.</summary>
public abstract class ProjectPageContextBase : LocalisedContextBase
{
    /// <summary>The person the project's activity names.</summary>
    private protected static readonly PersonSummary MONA = new(8, "Mona Al-Saud", "mona@alnoor.example");

    /// <summary>The offers to undo a change, as the server answered it, made since <see cref="ShowKeepingOffers" /> opened the page.</summary>
    private protected List<UndoOffer> Offers { get; } = [];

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

    /// <summary>Opens the project's Timeline and keeps each offer to undo a change made there.</summary>
    private protected IRenderedComponent<ProjectPage> ShowTimelineKeepingOffers() => ShowKeepingOffers(ProjectLink.TimelinePathOf(DefaultServerAnswers.LAUNCH));

    /// <summary>Opens the page at <paramref name="path" /> and keeps each offer to undo a change made there.</summary>
    private protected IRenderedComponent<ProjectPage> ShowKeepingOffers(string path)
    {
        Services.GetRequiredService<IUndoOffers>().Offered += KeepOffer;
        Services.GetRequiredService<NavigationManager>().NavigateTo(path);
        return Show();
    }

    private void KeepOffer(object? sender, UndoOffer offer)
    {
        Offers.Add(offer);
        if (offer.Answer is { } answer)
            _ = KeepAnsweredAsync(offer, answer);
    }

    /// <summary>Has <paramref name="answer" /> take the place of <paramref name="offer" />, or takes that away when it is null or refused.</summary>
    private async Task KeepAnsweredAsync(UndoOffer offer, Task<UndoOffer?> answer)
    {
        await Task.WhenAny(answer);
        int index = Offers.IndexOf(offer);
        Offers.RemoveAt(index);
        if (answer.IsCompletedSuccessfully && answer.Result is { } answered)
            Offers.Insert(index, answered);
    }
}
