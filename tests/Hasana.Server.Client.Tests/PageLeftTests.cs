using Bunit;
using Hasana.Application.Calendar;
using Hasana.Application.Inbox;
using Hasana.Application.Setup;
using Hasana.Application.Views;
using Hasana.Domain.Calendar;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>A page left while Hasana has not answered yet raises nothing once the answer comes, and shows when it is opened again.</summary>
public sealed class PageLeftTests : LocalisedContextBase
{
    public PageLeftTests()
    {
        Services.AddSingleton<IBrowserTextArea>(new StubBrowserTextArea());
        Services.AddSingleton<IBrowserDragging>(new StubBrowserDragging());
    }

    [Fact]
    public async Task The_Inbox_left_before_the_calendar_arrives()
    {
        TaskCompletionSource<CalendarSettings> calendar = Server.Hold<IWorkingCalendarService, CalendarSettings>(service => service.GetCalendarSettingsAsync(default));

        await AssertInboxShowsAgainAsync(() => calendar.SetResult(new CalendarSettings(SetupForm.DEFAULT_WORK_WEEK, "Asia/Riyadh")));
    }

    [Fact]
    public async Task The_Inbox_with_an_item_open_left_before_its_default_arrives()
    {
        TaskCompletionSource<PageDefault> read = Server.Hold<ISavedViewService, PageDefault>(service => service.GetDefaultAsync(default!, default));
        Services.GetRequiredService<NavigationManager>().NavigateTo(InboxLink.PathOf(InboxView.All, DefaultServerAnswers.INBOX_ITEMS[0].Id));

        await AssertInboxShowsAgainAsync(() => read.SetResult(new PageDefault(null, true)));
    }

    /// <summary>Leaves the Inbox and opens it again, then checks that it shows its rows after <paramref name="answer" /> and that nothing was raised.</summary>
    private async Task AssertInboxShowsAgainAsync(Action answer)
    {
        Task<Exception> raised = Renderer.UnhandledException;
        Render<InboxPage>();
        await DisposeComponentsAsync();
        IRenderedComponent<InboxPage> again = Render<InboxPage>();

        answer();

        again.WaitForAssertion(() => Assert.NotEmpty(again.FindAll(".inbox-row")));
        Assert.False(raised.IsCompleted, raised.IsCompleted ? (await raised).ToString() : null);
    }
}
