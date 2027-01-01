using System.Globalization;
using System.Text.RegularExpressions;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.DependencyInjection;
using Hasana.Application.Projects;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.RemoteService;
using Hasana.Server.Client.DependencyInjection;
using Hasana.Server.Client.Extensions;
using Hasana.Server.Client.LiveUpdates;
using Hasana.Server.Client.Offline;
using Hasana.Server.Client.Browser;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.Components;

namespace Hasana.Server.Client.Tests;

/// <summary>The base for component tests: the interface's own services and strings, with JS calls answered loosely.</summary>
public abstract partial class LocalisedContextBase : BunitContext
{
    private const int PHONE_WIDTH_PX = 320;
    private const int TAILWIND_SPACING_PX = 4;
    private const int WAIT_LIMIT_SECONDS = 30;

    /// <summary>The attributes whose words a person reads or hears.</summary>
    private static readonly string[] SHOWN_ATTRIBUTES = ["title", "aria-label", "placeholder", "alt"];

    /// <summary>The code of every listed language, for theories that render a screen in each.</summary>
    public static readonly TheoryData<string> LANGUAGES = new(Language.LISTED.Select(language => language.Code));

    private readonly List<IRenderedComponent<IComponent>> _screens = [];

    /// <summary>The fake remote server backing every generated service proxy in this test.</summary>
    protected FakeRemoteServer Server { get; } = new();

    /// <summary>The browser's side of branding in this test.</summary>
    private protected StubBrowserBranding Branding { get; } = new();

    /// <summary>The browser's side of push in this test, unsupported unless the test says otherwise.</summary>
    private protected StubBrowserPush Push { get; } = new();

    /// <summary>The browser's side of a page without a connection in this test.</summary>
    private protected StubBrowserOffline Offline { get; } = new();

    /// <summary>The browser's side of the search box in this test.</summary>
    private protected StubBrowserSearchBox Box { get; } = new();

    /// <summary>Starts in the default language, because a previous test's <see cref="UseLanguage" /> would otherwise stay on the thread it ran on.</summary>
    protected LocalisedContextBase()
    {
        UseLanguage(Language.WORKSPACE_DEFAULT.Code);
        Services.AddServerClient();
        Services.AddSingleton(Server);
        Services.AddSingleton<IRemoteServiceInvoker>(Server);
        Services.AddApplicationClient();
        Services.AddSingleton<IChangeFeed, StubChangeFeed>();
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Services.AddSingleton<IBrowserBranding>(Branding);
        Services.AddSingleton<IBrowserPush>(Push);
        Services.AddSingleton<IBrowserSearchBox>(Box);
        Services.AddSingleton<IBrowserShortcuts>(new StubBrowserShortcuts());
        Services.AddSingleton<IBrowserCopies>(new StubBrowserCopies());
        Services.AddSingleton<IBrowserOffline>(Offline);
        Services.AddSingleton<IBrowserSelecting>(new StubBrowserSelecting());
        DefaultServerAnswers.Configure(Server);
        JSInterop.Mode = JSRuntimeMode.Loose;
        DefaultWaitTimeout = TimeSpan.FromSeconds(WAIT_LIMIT_SECONDS);
    }

    public override IRenderedComponent<TComponent> Render<TComponent>(Action<ComponentParameterCollectionBuilder<TComponent>>? parameterBuilder = null)
    {
        IRenderedComponent<TComponent> screen = base.Render(parameterBuilder);
        if (screen is IRenderedComponent<IComponent> rendered)
            _screens.Add(rendered);

        return screen;
    }

    /// <summary>Every query the screen has loaded a project with, in the order sent.</summary>
    protected IReadOnlyList<ProjectQuery> ProjectLoads() => Server.Sent<IProjectService, ProjectQuery>(service => service.GetProjectAsync(default!, default));

    /// <summary>Applies the listed language with this code to the current test's async flow.</summary>
    protected static Language UseLanguage(string code)
    {
        Language language = Language.Find(code) ?? throw new ArgumentException($"{code} is not a listed language.", nameof(code));
        CultureInfo culture = language.CreateCulture();
        CultureInfo.CurrentCulture = culture;
        CultureInfo.CurrentUICulture = culture;
        return language;
    }

    /// <summary>Waits until the screen's editors have their stored drafts in and take typing, as a person would before typing.</summary>
    protected static IRenderedComponent<TComponent> WaitUntilEditable<TComponent>(IRenderedComponent<TComponent> screen) where TComponent : IComponent
    {
        screen.WaitForState(() => screen.FindAll("fieldset[disabled]").Count == 0);
        return screen;
    }

    /// <summary>
    ///     Reads <paramref name="text" /> with the narrow no-break space that Linux ICU puts before AM/PM as a plain space, so
    ///     expected times match on every platform.
    /// </summary>
    protected static string? PlainSpaces(string? text) => text?.Replace('\u202F', ' ');

    /// <summary><paramref name="day" /> as a screen writes it in its own year, such as "24 Dec".</summary>
    protected static string Written(DateOnly day) => day.ToDayAndMonth(day);

    /// <summary><paramref name="text" /> with each run of whitespace, such as markup's line breaks, made one space.</summary>
    protected static string Flat(string text) => Whitespace().Replace(text, " ");

    /// <summary>The words that tell which question of a Form shows on <paramref name="page" />, without the marks that keep their direction.</summary>
    protected static string Step<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent =>
        page.Find("#form-step").TextContent.Replace("\u2068", string.Empty).Replace("\u2069", string.Empty);

    /// <summary>Opens the Views menu of <paramref name="page" />, which holds what saves, resets and manages its views.</summary>
    protected static void OpenViewMenu<TPage>(IRenderedComponent<TPage> page) where TPage : IComponent => page.Find("#view-menu-toggle").Click();

    /// <summary>Renders the page as the shell does for <paramref name="person" /> signed in.</summary>
    protected IRenderedComponent<TPage> RenderSignedIn<TPage>(SignedInPerson person, Action<ComponentParameterCollectionBuilder<TPage>>? page = null) where TPage : IComponent =>
        Render<CascadingValue<SignedInPerson>>(parameters => parameters
            .Add(value => value.Value, person)
            .AddChildContent(page)).FindComponent<TPage>();

    /// <summary>
    ///     Checks through the markup that <paramref name="screen" /> fits a phone: no inline styles beyond custom
    ///     properties, which lay nothing out by themselves, and no fixed width wider than a phone. bUnit has no layout engine to measure with.
    /// </summary>
    protected static void AssertFitsAPhone<TComponent>(IRenderedComponent<TComponent> screen) where TComponent : IComponent
    {
        Assert.All(screen.FindAll("[style]"), element => Assert.Matches(CustomPropertiesOnly(), element.GetAttribute("style")!));
        Assert.All(screen.FindAll("[class]").SelectMany(element => element.ClassList), FitsAPhone);
    }

    /// <summary>Saves a password on <paramref name="page" /> and checks that it then stays there with <paramref name="notice" /> and the provider's button alone.</summary>
    protected void AssertSendsToProviderOnceSaved<TPage>(IRenderedComponent<TPage> page, string notice) where TPage : IComponent
    {
        page.Find("#password").Change("a long and memorable passphrase");
        page.Find("form").Submit();

        Assert.Equal(notice, page.Find("#password-saved").TextContent);
        Assert.Single(page.FindAll("#provider-sign-in"));
        Assert.Empty(page.FindAll("form"));
        Assert.Empty(Services.GetRequiredService<BunitNavigationManager>().History);
        AssertFitsAPhone(page);
    }

    /// <summary>Fails the test when a screen it rendered ends with a date written in numbers; xunit disposes a test this way alone.</summary>
    protected override async ValueTask DisposeAsyncCore()
    {
        try
        {
            Assert.Empty(_screens.Where(screen => !screen.IsDisposed).SelectMany(NumericDatesIn));
        }
        finally
        {
            await base.DisposeAsyncCore();
        }
    }

    /// <summary>The words on <paramref name="screen" /> that hold a date written in numbers.</summary>
    protected static IEnumerable<string> NumericDatesIn(IRenderedComponent<IComponent> screen)
    {
        if (!NumericDate().IsMatch(screen.Markup))
            return [];

        IEnumerable<string> texts = screen.Nodes.SelectMany(node => node.DescendantsAndSelf<IText>()).Select(text => text.Data);
        IEnumerable<string> attributes = screen.FindAll("*").SelectMany(element => SHOWN_ATTRIBUTES.Select(element.GetAttribute)).OfType<string>();
        return texts.Concat(attributes).Where(text => NumericDate().IsMatch(text));
    }

    private static void FitsAPhone(string cssClass)
    {
        Match width = FixedWidth().Match(cssClass);
        if (!width.Success)
            return;

        Assert.True(int.Parse(width.Groups["units"].Value) * TAILWIND_SPACING_PX <= PHONE_WIDTH_PX, $"{cssClass} is wider than a phone.");
    }

    /// <summary>
    ///     A date with a year, or a day and month of which one is past 12, as other pairs are read as counts. A release number has no year of four digits, which
    ///     tells it from a date with points.
    /// </summary>
    [GeneratedRegex(
        """
        (?<!\d|\d[./])(?:
          \d{4}\u200f?(?<mark>[/.-])\d{1,2}\u200f?\k<mark>\d{1,2}
        | \d{1,2}\u200f?(?<mark>[/.-])\d{1,2}\u200f?\k<mark>\d{4}
        | \d{1,2}\u200f?(?<mark>[/-])\d{1,2}\u200f?\k<mark>\d{2}
        | (?:1[3-9]|2\d|3[01])\u200f?/(?:0?[1-9]|1[0-2])
        | (?:0?[1-9]|1[0-2])\u200f?/(?:1[3-9]|2\d|3[01])
        )(?!\d|[./]\d)
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex NumericDate();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    [GeneratedRegex(@"^\s*(?:--[\w-]+\s*:[^;]*(?:;\s*|$))*$")]
    private static partial Regex CustomPropertiesOnly();

    [GeneratedRegex(@"^(?:\w+:)*(?:min-)?w-(?<units>\d+)$")]
    private static partial Regex FixedWidth();
}
