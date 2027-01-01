using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Palette;
using Hasana.Application.SignIn;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Shortcuts;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class CommandPaletteTests : LocalisedContextBase
{
    private const string PALETTE = "#command-palette";
    private const string FIELD = "#palette-text";
    private const string RECENT_KEY = "hasana.recent.1";

    private static readonly PaletteItem COVER = new() { Kind = PaletteKind.Task, Id = 118, Name = "Design the cover", Place = "Launch", ProjectId = 1 };

    /// <summary>One item of each kind the server finds by name, in no order of its own.</summary>
    private static readonly IReadOnlyList<PaletteItem> FOUND =
    [
        COVER,
        new() { Kind = PaletteKind.Task, Id = 119, Name = "تصميم Design", IsClosed = true },
        new() { Kind = PaletteKind.Portfolio, Id = 6, Name = "Design work" },
        new() { Kind = PaletteKind.Form, Id = 71, Name = "Design request", Place = "Art", LinkKey = new Guid("6f1c2a52-6f0f-4f3b-9f53-3f0f9f1a7d11") },
        new() { Kind = PaletteKind.Goal, Id = 61, Name = "Design faster" },
        new() { Kind = PaletteKind.Goal, Id = 62, Name = "Design awards", Place = "Art", IsClosed = true },
        new() { Kind = PaletteKind.Person, Id = 10, Name = "Dina Design", Place = "dina@alnoor.example" },
        new() { Kind = PaletteKind.Team, Id = 3, Name = "Design" },
        new() { Kind = PaletteKind.Project, Id = 4, Name = "Design system", Place = "Design", IsClosed = true },
    ];

    private readonly StubBrowserAppearance _appearance = new();
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserShortcuts _keyboard = new();
    private readonly StubBrowserStorage _storage = new();
    private readonly FakeTimeProvider _clock = new(DefaultServerAnswers.POSTED);

    private string Address
    {
        get
        {
            BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
            return navigation.ToBaseRelativePath(navigation.Uri);
        }
    }

    public CommandPaletteTests()
    {
        Services.AddSingleton<IBrowserAppearance>(_appearance);
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
        Services.AddSingleton<IBrowserStorage>(_storage);
        Services.AddSingleton<TimeProvider>(_clock);
    }

    [Theory]
    [InlineData("en", "Command palette", "Opened recently", "Pages", "G then H")]
    [InlineData("ar", "لوحة الأوامر", "المفتوحة مؤخرًا", "الصفحات", "G ثم H")]
    public async Task Before_typing_it_lists_what_was_opened_last_and_the_pages_with_their_keys(string code, string title, string recent, string pages, string home)
    {
        UseLanguage(code);
        _storage.Values[RECENT_KEY] = "hasana:task/118 hasana:project/9 hasana:project/4";
        AnswerFound([COVER, FOUND[^1], new PaletteItem { Kind = PaletteKind.Intake, Id = 3, Name = "Design" }]);

        IRenderedComponent<MainLayout> shell = await OpenAsync();

        Assert.Equal(title, shell.Find(PALETTE).GetAttribute("aria-label"));
        Assert.Equal([recent, pages], Headings(shell));
        Assert.Equal(["Design the cover", "Design system"], Names(shell).Take(2));
        Assert.Equal(7, Names(shell).Count);
        Assert.Contains(home, Flat(Options(shell)[2].TextContent));
        PaletteForm sent = Assert.Single(Sent());
        Assert.Equal([new MentionLink(MentionKind.Task, 118), new MentionLink(MentionKind.Project, 9), new MentionLink(MentionKind.Project, 4)], sent.Recent);
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", new[] { "Best match", "Goals", "Forms", "Tasks", "Portfolios", "Projects", "People" }, "Archived", "Closed", "Closed", "Organisation goal", "Search for design", "9 results")]
    [InlineData("ar", new[] { "أفضل تطابق", "الأهداف", "النماذج", "المهام", "المحافظ", "المشاريع", "الأشخاص" }, "مؤرشف", "مغلقة", "مغلق", "هدف المنظمة", "البحث عن design", "9 نتائج")]
    public async Task Typed_words_find_the_best_match_and_the_others_in_the_order_of_each_groups_best_with_Search_last(string code, string[] groups, string archived, string closed, string closedGoal, string organisation,
        string search, string count)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound(FOUND);

        await SearchAsync(shell, "design");

        Assert.Equal(groups, Headings(shell));
        IReadOnlyList<IElement> options = Options(shell);
        Assert.Equal(["Design", "Design faster", "Design awards", "Design request", "Design the cover", "تصميم Design", "Design work", "Design system", "Dina Design"], Names(shell).SkipLast(1));
        Assert.Equal(search, Plain(Names(shell)[^1]));
        Assert.Contains(archived, options[7].TextContent);
        Assert.Contains(closed, options[5].TextContent);
        Assert.DoesNotContain(closed, options[4].TextContent);
        Assert.Contains(organisation, options[1].TextContent);
        Assert.Contains(closedGoal, options[2].TextContent);
        Assert.Contains("Art", options[3].TextContent);
        Assert.Equal(count, shell.Find("#palette-status").TextContent);
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", "goals")]
    [InlineData("ar", "الأهداف")]
    [InlineData("ar", "goals")]
    public async Task Typing_the_name_of_the_Goals_page_goes_there(string code, string typed)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([]);
        await SearchAsync(shell, typed);

        await PressAsync(shell, KeyNames.ENTER);

        Assert.Equal("goals", Address);
    }

    [Theory]
    [InlineData(118, "projects/1?task=118")]
    [InlineData(119, "my-tasks?task=119")]
    [InlineData(6, "portfolios/6")]
    [InlineData(61, "goals/61")]
    [InlineData(71, "forms/6f1c2a52-6f0f-4f3b-9f53-3f0f9f1a7d11")]
    [InlineData(10, "people/10")]
    [InlineData(3, "teams/3")]
    [InlineData(4, "projects/4")]
    public async Task Picking_an_item_opens_its_page_and_leaves_every_dialog(long id, string address)
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([FOUND.Single(item => item.Id == id)]);
        await SearchAsync(shell, "design");

        await PressAsync(shell, KeyNames.ENTER);

        Assert.Equal(address, Address);
        Assert.Equal(1, _elements.DialogsLeft);
        Assert.Empty(Options(shell));
    }

    [Fact]
    public async Task Pages_show_at_once_and_what_the_arrows_highlighted_stays_highlighted_when_more_is_found()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        TaskCompletionSource<IReadOnlyList<PaletteItem>> held = Server.Hold<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default));

        Task typing = shell.Find(FIELD).InputAsync("team");
        shell.WaitForAssertion(() => Assert.Equal(["Pages"], Headings(shell)));
        IReadOnlyList<string> before = Names(shell).SkipLast(1).ToList();
        Assert.Contains("Teams", before);
        Assert.Null(shell.Find(FIELD).GetAttribute("aria-activedescendant"));
        Assert.Equal("true", shell.Find("#palette-list").GetAttribute("aria-busy"));

        await PressAsync(shell, KeyNames.ARROW_DOWN);
        string? highlighted = shell.Find(FIELD).GetAttribute("aria-activedescendant");
        _clock.Advance(TimeSpan.FromSeconds(1));
        held.SetResult([new PaletteItem { Kind = PaletteKind.Team, Id = 3, Name = "Team One" }]);
        await typing;

        Assert.Equal(["Team One", .. before], Names(shell).SkipLast(1));
        Assert.NotNull(highlighted);
        Assert.Equal(highlighted, shell.Find(FIELD).GetAttribute("aria-activedescendant"));
        Assert.Equal([highlighted, highlighted], _elements.Shown);
    }

    [Fact]
    public async Task Enter_pressed_before_the_names_arrive_opens_the_first_once_they_do()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([COVER]);
        Task typing = shell.Find(FIELD).InputAsync("cover");

        await PressAsync(shell, KeyNames.ENTER);
        Assert.Equal(string.Empty, Address);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;

        Assert.Equal("projects/1?task=118", Address);
    }

    [Theory]
    [InlineData("re", "projects/4")]
    [InlineData("reports", "reports")]
    public async Task Enter_pressed_before_the_names_arrive_opens_the_best_match_and_not_a_page_listed_sooner(string typed, string address)
    {
        _storage.Values[RECENT_KEY] = "hasana:project/4";
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound(typed == "re" ? [new PaletteItem { Kind = PaletteKind.Project, Id = 4, Name = "Checkout rewrite", Match = NameMatch.Word }] : []);
        Task typing = shell.Find(FIELD).InputAsync(typed);
        Assert.Contains("Reports", Names(shell));

        await PressAsync(shell, KeyNames.ENTER);
        Assert.Equal(string.Empty, Address);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;

        Assert.Equal(address, Address);
        Assert.Equal([new MentionLink(MentionKind.Project, 4)], Sent()[^1].Recent);
    }

    [Fact]
    public async Task Enter_pressed_before_the_names_fail_to_arrive_opens_no_page_and_the_failure_is_said()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        Server.Fault<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), new HttpRequestException("Offline"));
        Task typing = shell.Find(FIELD).InputAsync("re");

        await PressAsync(shell, KeyNames.ENTER);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;

        Assert.Equal(string.Empty, Address);
        Assert.NotEmpty(shell.Find("#palette-status").TextContent);
    }

    [Fact]
    public async Task Enter_waits_for_the_persons_own_saved_searches_when_one_may_be_the_best_match()
    {
        TaskCompletionSource<IReadOnlyList<PaletteItem>> held = Server.Hold<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Task opening = shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        AnswerFound([COVER]);
        await SearchAsync(shell, "cover");

        await PressAsync(shell, KeyNames.ENTER);
        Assert.Equal(string.Empty, Address);
        held.SetResult([new PaletteItem { Kind = PaletteKind.SavedSearch, Id = 7, Name = "Cover", LinkKey = new Guid("0b0e8a55-93c5-4f0e-8a7e-6c1f2f5f0a07") }]);
        await opening;

        Assert.Equal("search?saved=0b0e8a55-93c5-4f0e-8a7e-6c1f2f5f0a07", Address);
    }

    [Fact]
    public async Task The_arrows_go_round_every_entry_and_the_last_one_searches()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([COVER]);
        await SearchAsync(shell, " cover ");
        Assert.Equal("palette-Task-118", shell.Find(FIELD).GetAttribute("aria-activedescendant"));

        await PressAsync(shell, KeyNames.ARROW_UP);
        Assert.Equal("palette-search", shell.Find(FIELD).GetAttribute("aria-activedescendant"));
        Assert.Equal(["false", "true"], Options(shell).Select(option => option.GetAttribute("aria-selected")));
        Assert.Equal("palette-search", _elements.Shown[^1]);
        await PressAsync(shell, KeyNames.ARROW_DOWN);
        Assert.Equal("palette-Task-118", shell.Find(FIELD).GetAttribute("aria-activedescendant"));

        await PressAsync(shell, KeyNames.ARROW_UP);
        await PressAsync(shell, KeyNames.ENTER);
        Assert.Equal("search?q=cover", Address);
    }

    [Fact]
    public async Task A_key_that_ends_a_word_being_composed_picks_nothing()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ENTER, IsComposing = true });

        Assert.Equal(0, _elements.DialogsLeft);
    }

    [Theory]
    [InlineData("en", "Couldn't read everything just now, so something may be missing here.")]
    [InlineData("ar", "تعذّرت قراءة كل شيء الآن، وقد تكون القائمة ناقصة.")]
    public async Task Names_that_fail_to_arrive_are_said_and_Search_still_works(string code, string failed)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        Server.Fault<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), new HttpRequestException("Offline"));

        await SearchAsync(shell, "cover");

        Assert.Equal(failed, shell.Find("#palette-status").TextContent);
        Assert.Equal(failed, shell.Find(".palette-none").TextContent.Trim());
        Assert.Equal("palette-search", shell.Find(FIELD).GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public async Task Intakes_and_saved_searches_that_fail_to_arrive_are_said()
    {
        const string failed = "Couldn't read everything just now, so something may be missing here.";
        Server.Fault<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), new HttpRequestException("Offline"));
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        Assert.Equal(failed, shell.Find("#palette-status").TextContent);
        AnswerFound([]);

        await SearchAsync(shell, "zzz");

        Assert.Equal(failed, shell.Find(".palette-none").TextContent.Trim());
    }

    [Fact]
    public async Task Names_found_show_before_the_opening_read_answers()
    {
        TaskCompletionSource<IReadOnlyList<PaletteItem>> held = Server.Hold<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default));
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Task opening = shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        AnswerFound([COVER]);

        await SearchAsync(shell, "cover");
        Assert.Equal(["Design the cover"], Names(shell).SkipLast(1));
        Assert.Equal(["Tasks"], Headings(shell));

        held.SetResult([new PaletteItem { Kind = PaletteKind.SavedSearch, Id = 7, Name = "Cover late", LinkKey = new Guid("0b0e8a55-93c5-4f0e-8a7e-6c1f2f5f0a07") }]);
        await opening;
        Assert.Equal(["Best match", "Tasks"], Headings(shell));
        Assert.Equal(["Cover late", "Design the cover"], Names(shell).SkipLast(1));
    }

    [Fact]
    public async Task Enter_pressed_before_the_names_arrive_does_not_sign_the_person_out_though_that_is_the_best_match()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([new PaletteItem { Kind = PaletteKind.Project, Id = 4, Name = "Signage", Match = NameMatch.Part }]);
        Task typing = shell.Find(FIELD).InputAsync("sign out");

        await PressAsync(shell, KeyNames.ENTER);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;

        Assert.Equal(["Sign out", "Signage"], Names(shell).SkipLast(1));
        Assert.Equal(string.Empty, Address);
        Assert.Empty(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
    }

    [Theory]
    [InlineData("en", "Nothing here has zzz in its name.")]
    [InlineData("ar", "لا يوجد هنا ما يحمل zzz في اسمه.")]
    public async Task Words_no_name_holds_say_so(string code, string nothing)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await SearchAsync(shell, "zzz");

        Assert.Equal(nothing, Plain(shell.Find("#palette-status").TextContent));
        Assert.Equal(nothing, Plain(shell.Find(".palette-none").TextContent.Trim()));
    }

    [Theory]
    [InlineData("en", "my ta", "my-tasks")]
    [InlineData("ar", "مهامي", "my-tasks")]
    [InlineData("ar", "my tasks", "my-tasks")]
    [InlineData("ar", "connected agents", "connected-agents")]
    [InlineData("en", "inbox snoozed", "inbox?view=snoozed")]
    [InlineData("en", "deleted", "deleted")]
    public async Task A_page_is_found_by_its_name_in_the_interface_language_and_in_English(string code, string text, string address)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await SearchAsync(shell, text);
        await PressAsync(shell, KeyNames.ENTER);

        Assert.Equal(address, Address);
    }

    [Fact]
    public async Task A_letter_many_pages_hold_lists_no_more_than_five_of_them()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await SearchAsync(shell, "i");

        Assert.Equal([1, 4], shell.FindAll($"{PALETTE} [role=group]").Take(2).Select(group => group.QuerySelectorAll("[role=option]").Length));
    }

    [Fact]
    public async Task Admin_pages_are_found_by_workspace_admins_alone()
    {
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, new SignedInPerson(2, "Omar Haddad", false, HasLetterShortcuts: true), false));
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await SearchAsync(shell, "deleted");

        Assert.Single(Options(shell));
    }

    [Theory]
    [InlineData("keyboard", "shortcut-list")]
    [InlineData("language", "language-dialog")]
    public async Task The_shortcut_list_and_the_language_open_from_it(string text, string dialog)
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        await SearchAsync(shell, text);

        await PressAsync(shell, KeyNames.ENTER);

        Assert.Equal(["command-palette", dialog], _elements.OpenedDialogs);
        Assert.NotNull(shell.Find($"dialog#{dialog}"));
    }

    [Theory]
    [InlineData("en", "theme", "Device theme", "Light theme", "Dark theme")]
    [InlineData("en", "appearance", "Device theme", "Light theme", "Dark theme")]
    [InlineData("ar", "theme", "مظهر الجهاز", "المظهر الفاتح", "المظهر الداكن")]
    [InlineData("ar", "مظهر", "مظهر الجهاز", "المظهر الفاتح", "المظهر الداكن")]
    public async Task The_themes_are_found_in_the_interface_language_and_in_English(string code, string text, params string[] themes)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await SearchAsync(shell, text);

        Assert.Equal(themes.Order(), Names(shell).Intersect(themes).Order());
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", "dark")]
    [InlineData("ar", "داكن")]
    public async Task Picking_a_theme_shows_it_at_once_and_on_every_picker(string code, string text)
    {
        UseLanguage(code);
        IRenderedComponent<AppearancePicker> picker = Render<AppearancePicker>();
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        await SearchAsync(shell, text);

        await PressAsync(shell, KeyNames.ENTER);

        Assert.Equal(Appearance.Dark, _appearance.Chosen);
        picker.WaitForAssertion(() => Assert.Equal("appearance-dark", Assert.Single(picker.FindAll("[aria-pressed=true]")).Id));
    }

    [Fact]
    public async Task The_task_whose_number_is_typed_is_listed_before_every_other_name_that_holds_it()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([new PaletteItem { Kind = PaletteKind.Project, Id = 4, Name = "118 nights" }, COVER with { Match = NameMatch.Number }]);

        await SearchAsync(shell, "#118");

        Assert.Equal(["Best match", "Projects"], Headings(shell));
        await PressAsync(shell, KeyNames.ENTER);
        Assert.Equal("projects/1?task=118", Address);
    }

    [Fact]
    public async Task A_person_signs_out_from_it()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        await SearchAsync(shell, "sign out");

        await PressAsync(shell, KeyNames.ENTER);

        Assert.Single(Server.CallsTo<ISignInService>(service => service.SignOutAsync(default)));
    }

    [Fact]
    public async Task Own_Intakes_and_saved_searches_are_found_by_name()
    {
        AnswerFound([new PaletteItem { Kind = PaletteKind.Intake, Id = 3, Name = "Design" }, new PaletteItem { Kind = PaletteKind.SavedSearch, Id = 7, Name = "Design late", LinkKey = new Guid("0b0e8a55-93c5-4f0e-8a7e-6c1f2f5f0a07") }]);
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([]);

        await SearchAsync(shell, "design");

        Assert.Equal(["Best match", "Saved searches"], Headings(shell));
        await PressAsync(shell, KeyNames.ARROW_DOWN);
        await PressAsync(shell, KeyNames.ENTER);
        Assert.Equal("search?saved=0b0e8a55-93c5-4f0e-8a7e-6c1f2f5f0a07", Address);
    }

    [Fact]
    public async Task Opening_it_while_it_is_open_keeps_what_was_typed_and_opening_it_again_starts_anew()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        await SearchAsync(shell, "cover");

        await shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        Assert.Equal("cover", shell.Find(FIELD).GetAttribute("value"));
        Assert.Single(_elements.OpenedDialogs);

        await shell.Find(PALETTE).TriggerEventAsync("onclose", EventArgs.Empty);
        await shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        Assert.Equal(string.Empty, shell.Find(FIELD).GetAttribute("value"));
        Assert.Equal(["Pages"], Headings(shell));
    }

    [Fact]
    public async Task With_the_letters_off_the_pages_show_no_keys()
    {
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, new SignedInPerson(2, "Omar Haddad", false, HasLetterShortcuts: false), false));

        IRenderedComponent<MainLayout> shell = await OpenAsync();

        Assert.NotEmpty(Options(shell));
        Assert.Empty(shell.FindAll($"{PALETTE} kbd"));
    }

    private static List<IElement> Options(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{PALETTE} [role=option]").ToList();

    private static List<string> Names(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{PALETTE} .palette-name").Select(name => name.TextContent.Trim()).ToList();

    private static List<string> Headings(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{PALETTE} [role=group] > .palette-heading").Select(heading => heading.TextContent).ToList();

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private static Task PressAsync(IRenderedComponent<MainLayout> shell, string key) => shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = key });

    private void AnswerFound(IReadOnlyList<PaletteItem> found) => Server.Answer<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default), found);

    private IReadOnlyList<PaletteForm> Sent() => Server.Sent<IPaletteService, PaletteForm>(service => service.FindAsync(default!, default));

    private async Task<IRenderedComponent<MainLayout>> OpenAsync()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        return shell;
    }

    private async Task SearchAsync(IRenderedComponent<MainLayout> shell, string text)
    {
        Task typing = shell.Find(FIELD).InputAsync(text);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await typing;
    }
}
