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
    private const string FIELD = "#search-box";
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
    [InlineData("en", "Opened recently", "Pages", "G then H")]
    [InlineData("ar", "المفتوحة مؤخرًا", "الصفحات", "G ثم H")]
    public async Task Before_typing_it_lists_what_was_opened_last_and_the_pages_with_their_keys(string code, string recent, string pages, string home)
    {
        UseLanguage(code);
        _storage.Values[RECENT_KEY] = "hasana:task/118 hasana:project/9 hasana:project/4";
        AnswerFound([COVER, FOUND[^1], new PaletteItem { Kind = PaletteKind.Intake, Id = 3, Name = "Design" }]);

        IRenderedComponent<MainLayout> shell = await OpenAsync();

        Assert.Equal([recent, pages], Headings(shell));
        Assert.Equal(["Design the cover", "Design system"], Names(shell).Take(2));
        Assert.Equal(7, Names(shell).Count);
        Assert.Contains(home, Flat(Options(shell)[2].TextContent));
        PaletteForm sent = Assert.Single(Sent());
        Assert.Equal([new MentionLink(MentionKind.Task, 118), new MentionLink(MentionKind.Project, 9), new MentionLink(MentionKind.Project, 4)], sent.Recent);
        AssertFitsAPhone(shell);
    }

    [Theory]
    [InlineData("en", new[] { "Best match", "Goals", "Forms", "Tasks", "Portfolios", "Projects", "People" }, "Archived", "Closed", "Closed", "Organisation goal", "All results for “design”", "9 results")]
    [InlineData("ar", new[] { "أفضل تطابق", "الأهداف", "النماذج", "المهام", "المحافظ", "المشاريع", "الأشخاص" }, "مؤرشف", "مغلقة", "مغلق", "هدف المنظمة", "كل النتائج عن «design»", "9 نتائج")]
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
    public async Task A_key_that_ends_a_word_being_composed_leaves_the_list_open()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ESCAPE, IsComposing = true });

        Assert.NotEmpty(Options(shell));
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

        Assert.Equal([dialog], _elements.OpenedDialogs);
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

        await PressAsync(shell, KeyNames.ESCAPE);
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
        Assert.Empty(shell.FindAll($"{PALETTE} .palette-option kbd"));
    }

    [Theory]
    [InlineData(Shortcut.OpenPalette)]
    [InlineData(Shortcut.GoToSearch)]
    [InlineData(null)]
    public async Task A_click_and_every_key_open_the_same_list_and_nothing_is_read_before(Shortcut? shortcut)
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.Empty(Sent());
        Assert.Equal("false", shell.Find(FIELD).GetAttribute("aria-expanded"));

        await (shortcut is { } key ? shell.InvokeAsync(() => _keyboard.PressAsync(key)) : shell.Find(FIELD).ClickAsync());

        Assert.Equal(["Pages"], Headings(shell));
        Assert.Equal(1, Box.Entered);
        Assert.Single(Sent());
        Assert.Equal(("true", "palette-list"), (shell.Find(FIELD).GetAttribute("aria-expanded"), shell.Find(FIELD).GetAttribute("aria-controls")));
        Assert.Equal(shell.Find($"{PALETTE} [aria-selected=true]").Id, shell.Find(FIELD).GetAttribute("aria-activedescendant"));
    }

    [Fact]
    public async Task Typing_in_the_closed_box_opens_the_list_with_the_words_and_asks_once_after_a_pause()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        AnswerFound([COVER]);

        Task first = shell.Find(FIELD).InputAsync("c");
        Task second = shell.Find(FIELD).InputAsync("cover ");
        Assert.DoesNotContain(Sent(), form => form.Text.Length > 0);
        _clock.Advance(TimeSpan.FromSeconds(1));
        await Task.WhenAll(first, second);

        Assert.Equal("cover", Assert.Single(Sent(), form => form.Text.Length > 0).Text);
        Assert.Equal("cover ", shell.Find(FIELD).GetAttribute("value"));
        Assert.Equal(["Design the cover"], Names(shell).SkipLast(1));
        Assert.Equal(string.Empty, Address);
    }

    [Theory]
    [InlineData("")]
    [InlineData("search?q=rig")]
    public async Task Control_Enter_with_nothing_typed_opens_nothing(string address)
    {
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo(address);
        IRenderedComponent<MainLayout> shell = await OpenAsync();

        await shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ENTER, CtrlKey = true });

        Assert.Equal(address, Address);
        Assert.NotEmpty(Options(shell));
    }

    [Theory]
    [InlineData("", false)]
    [InlineData("search?q=rig", true)]
    public async Task Closing_the_list_gives_the_cursor_back_to_the_words_of_the_search_page_alone(string address, bool isBackInField)
    {
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo(address);

        await OpenAsync();

        Assert.Equal(isBackInField, Box.IsBackInField);
    }

    [Fact]
    public async Task The_words_of_the_search_page_are_back_in_the_box_before_the_cursor()
    {
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo("search?q=rig");
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        string? words = null;
        Box.Leaving = () => words = shell.Find(FIELD).GetAttribute("value");

        await PressAsync(shell, KeyNames.ESCAPE);

        Assert.Equal("rig", words);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task The_cursor_is_put_in_the_box_though_its_script_did_not_load(bool isBroken)
    {
        Box.IsBroken = isBroken;

        await OpenAsync();

        Assert.Equal(isBroken ? ["search-box"] : Array.Empty<string>(), _elements.Focused);
    }

    [Theory]
    [InlineData("en", "Close")]
    [InlineData("ar", "إغلاق")]
    public async Task A_button_closes_the_list_where_no_key_can(string code, string close)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        Assert.Equal(close, shell.Find("#search-close").TextContent.Trim());

        await shell.Find("#search-close").ClickAsync();

        Assert.Empty(Options(shell));
        Assert.Empty(shell.FindAll("#search-close"));
        Assert.Equal(1, Box.Left);
    }

    [Theory]
    [InlineData("sign", "De<b>sign</b> the cover")]
    [InlineData("cover des", "<b>Des</b>ign the <b>cover</b>")]
    public async Task The_typed_letters_stand_out_in_the_names_found(string typed, string name)
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([COVER with { Match = NameMatch.Part }]);

        await SearchAsync(shell, typed);

        Assert.Equal(name, shell.Find("#palette-Task-118 bdi").InnerHtml);
    }

    [Fact]
    public async Task Escape_and_a_click_outside_close_the_list_empty_the_box_and_give_focus_back()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        await SearchAsync(shell, "cover");

        await PressAsync(shell, KeyNames.ESCAPE);
        Assert.Empty(Options(shell));
        Assert.Equal((string.Empty, 1), (shell.Find(FIELD).GetAttribute("value"), Box.Left));

        await SearchAsync(shell, "cover");
        await shell.Find(".search-layer [data-menu-backdrop]").ClickAsync();
        Assert.Empty(Options(shell));
        Assert.Equal((string.Empty, 2), (shell.Find(FIELD).GetAttribute("value"), Box.Left));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Names_that_arrive_after_the_list_closed_or_the_page_was_left_open_nothing_though_Enter_was_pressed(bool isPageLeft)
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        TaskCompletionSource<IReadOnlyList<PaletteItem>> held = Server.Hold<IPaletteService, IReadOnlyList<PaletteItem>>(service => service.FindAsync(default!, default));
        Task typing = shell.Find(FIELD).InputAsync("cover");
        _clock.Advance(TimeSpan.FromSeconds(1));
        await PressAsync(shell, KeyNames.ENTER);

        if (isPageLeft)
            await shell.InvokeAsync(() => Services.GetRequiredService<BunitNavigationManager>().NavigateTo("/goals"));
        else
            await PressAsync(shell, KeyNames.ESCAPE);

        held.SetResult([COVER]);
        await typing;

        Assert.Equal(isPageLeft ? "goals" : string.Empty, Address);
        Assert.Empty(Options(shell));
        Assert.Equal(string.Empty, shell.Find(FIELD).GetAttribute("value"));
    }

    [Fact]
    public async Task A_page_that_changes_its_own_address_leaves_the_list_and_the_words()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("/goals");
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        await SearchAsync(shell, "cover");

        await shell.InvokeAsync(() => navigation.NavigateTo("/goals?period=2"));

        Assert.NotEmpty(Options(shell));
        Assert.Equal("cover", shell.Find(FIELD).GetAttribute("value"));
    }

    [Theory]
    [InlineData("en", "All", "Projects", "Tasks", "Actions", "Tasks: 2 results")]
    [InlineData("ar", "الكل", "المشاريع", "المهام", "الإجراءات", "المهام: نتيجتان")]
    public async Task Tab_moves_through_the_kinds_that_have_a_match_and_round_again(string code, string all, string projects, string tasks, string actions, string status)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        Assert.Empty(shell.FindAll("[role=tab]"));
        AnswerFound([COVER, FOUND[1], FOUND[^1]]);
        await SearchAsync(shell, "design");

        Assert.Equal([all, projects, tasks], shell.FindAll("[role=tab]:not([disabled])").Select(tab => tab.TextContent));
        Assert.Contains(actions, shell.FindAll("[role=tab][disabled]").Select(tab => tab.TextContent));
        Assert.Equal(all, ShownKind(shell));

        await PressAsync(shell, KeyNames.TAB);
        await PressAsync(shell, KeyNames.TAB);
        Assert.Equal(tasks, ShownKind(shell));
        Assert.Equal([tasks], Headings(shell));
        Assert.Equal(["Design the cover", "تصميم Design"], Names(shell).SkipLast(1));
        Assert.Equal(status, Plain(shell.Find("#palette-status").TextContent));
        Assert.Equal("palette-Task-118", shell.Find(FIELD).GetAttribute("aria-activedescendant"));

        await PressAsync(shell, KeyNames.TAB);
        Assert.Equal(all, ShownKind(shell));
        await shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.TAB, ShiftKey = true });
        Assert.Equal(tasks, ShownKind(shell));
        AssertFitsAPhone(shell);
    }

    [Fact]
    public async Task A_kind_picked_stays_while_words_are_typed_on_and_gives_way_once_nothing_of_it_matches()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([COVER, FOUND[^1]]);
        await SearchAsync(shell, "design");
        await shell.Find("#palette-kind-SearchKindTask").ClickAsync();

        await SearchAsync(shell, "design t");
        Assert.Equal("Tasks", ShownKind(shell));

        AnswerFound([FOUND[^1]]);
        await SearchAsync(shell, "design s");
        Assert.Equal("All", ShownKind(shell));
        Assert.Equal(["Best match"], Headings(shell));
    }

    [Fact]
    public async Task Control_Enter_shows_all_the_results_whatever_is_highlighted()
    {
        IRenderedComponent<MainLayout> shell = await OpenAsync();
        AnswerFound([COVER]);
        await SearchAsync(shell, "cover");

        await shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = KeyNames.ENTER, CtrlKey = true });

        Assert.Equal("search?q=cover", Address);
        Assert.Empty(Options(shell));
        Assert.Equal("cover", shell.Find(FIELD).GetAttribute("value"));
    }

    [Fact]
    public async Task On_the_search_page_Control_K_lists_with_nothing_typed_and_closing_brings_the_words_back()
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("/search?q=rig&scope=project%3A1");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        await shell.Find(FIELD).ClickAsync();
        Assert.Empty(Options(shell));
        Assert.Equal("Search", shell.Find(FIELD).GetAttribute("placeholder"));

        await shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        Assert.NotEmpty(Options(shell));
        Assert.Equal(string.Empty, shell.Find(FIELD).GetAttribute("value"));
        Assert.Empty(shell.FindAll(".search-chip"));
        await SearchAsync(shell, "cover");
        Assert.Equal("search?q=rig&scope=project%3A1", Address);

        await PressAsync(shell, KeyNames.ESCAPE);
        Assert.Equal("rig", shell.Find(FIELD).GetAttribute("value"));
        Assert.Single(shell.FindAll(".search-chip"));

        await shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        await SearchAsync(shell, "cover");
        await shell.Find("#palette-search").ClickAsync();
        Assert.Equal("search?q=cover", Address);
        Assert.Equal("cover", shell.Find(FIELD).GetAttribute("value"));
    }

    [Fact]
    public async Task Words_typed_on_the_search_page_just_before_the_list_opens_are_searched_and_come_back()
    {
        Services.GetRequiredService<BunitNavigationManager>().NavigateTo("/search?q=rig");
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Task typing = shell.Find(FIELD).InputAsync("rigs");

        await shell.InvokeAsync(() => _keyboard.PressAsync(Shortcut.OpenPalette));
        await typing;
        Assert.Equal("search?q=rigs", Address);

        await PressAsync(shell, KeyNames.ESCAPE);
        Assert.Equal("rigs", shell.Find(FIELD).GetAttribute("value"));
    }

    private static string ShownKind(IRenderedComponent<MainLayout> shell) => shell.Find("[role=tab][aria-selected=true]").TextContent;

    private static List<IElement> Options(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{PALETTE} [role=option]").ToList();

    private static List<string> Names(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{PALETTE} .palette-name").Select(name => name.TextContent.Trim()).ToList();

    private static List<string> Headings(IRenderedComponent<MainLayout> shell) => shell.FindAll($"{PALETTE} [role=group] > .palette-heading").Select(heading => heading.TextContent).ToList();

    private static string Plain(string text) => text.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);

    private static Task PressAsync(IRenderedComponent<MainLayout> shell, string key) =>
        key == KeyNames.ENTER ? shell.Find("form[role=search]").SubmitAsync() : shell.Find(FIELD).KeyDownAsync(new KeyboardEventArgs { Key = key });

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
