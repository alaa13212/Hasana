using Bunit;
using Hasana.Application.Activity;
using Hasana.Application.Inbox;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Layout;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>The replaced text an address opens over its page.</summary>
public sealed class ReplacedTextTests : LocalisedContextBase
{
    private const string DIALOG = "#replaced-text";
    private const string PAGE = "projects/2?view=overview";

    private readonly StubBrowserElements _elements = new();

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public ReplacedTextTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IInboxService, ReplacedText>(service => service.GetReplacedTextAsync(0, default), new ReplacedText("Omar Salem replaced words you saved", DefaultServerAnswers.POSTED,
            new DescriptionDiff([new DiffLine(DiffKind.Same, [new DiffPart(DiffKind.Removed, "Thursday"), new DiffPart(DiffKind.Added, "Sunday")])])));
    }

    [Theory]
    [InlineData("en", "Description changes")]
    [InlineData("ar", "تغييرات الوصف")]
    public void An_address_that_names_a_replaced_text_opens_it_and_forgets_it_once_closed(string code, string title)
    {
        UseLanguage(code);
        Navigation.NavigateTo($"{PAGE}&{InboxLink.REPLACED_QUERY}=5");

        IRenderedComponent<AddressedReplacedText> page = Render<AddressedReplacedText>();

        page.WaitForAssertion(() => Assert.Equal(("Thursday", "Sunday"), (page.Find($"{DIALOG} del").TextContent, page.Find($"{DIALOG} ins").TextContent)));
        Assert.Equal(title, page.Find($"{DIALOG} h2").TextContent);
        Assert.Contains("Omar Salem replaced words you saved", page.Find(DIALOG).TextContent, StringComparison.Ordinal);
        Assert.Equal(["replaced-text"], _elements.OpenedDialogs);
        Assert.Equal(5, Assert.Single(Server.Sent<IInboxService, long>(service => service.GetReplacedTextAsync(0, default))));
        AssertFitsAPhone(page);

        page.Find(DIALOG).TriggerEvent("onclose", EventArgs.Empty);

        Assert.EndsWith(PAGE, Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_replaced_text_the_reader_may_no_longer_read_says_so(string code)
    {
        UseLanguage(code);
        Server.Refuse<IInboxService, ReplacedText>(service => service.GetReplacedTextAsync(0, default), Refusal.UnknownInboxItem);
        Navigation.NavigateTo($"{PAGE}&{InboxLink.REPLACED_QUERY}=5");

        IRenderedComponent<AddressedReplacedText> page = Render<AddressedReplacedText>();

        page.WaitForAssertion(() => Assert.NotEmpty(page.Find($"{DIALOG} [role=alert]").TextContent.Trim()));
        Assert.Empty(page.FindAll(".loading"));
    }

    [Fact]
    public void An_address_that_names_none_opens_nothing()
    {
        UseLanguage("en");
        Navigation.NavigateTo(PAGE);

        IRenderedComponent<AddressedReplacedText> page = Render<AddressedReplacedText>();

        Assert.Empty(page.FindAll("dialog"));
        Assert.Empty(_elements.OpenedDialogs);
    }
}
