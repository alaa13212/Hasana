using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Shortcuts;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Layout;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class ShortcutTests : LocalisedContextBase
{
    private readonly StubBrowserElements _elements = new();
    private readonly StubBrowserShortcuts _keyboard = new();

    public ShortcutTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<IBrowserShortcuts>(_keyboard);
    }

    [Theory]
    [InlineData(Shortcut.GoHome, "")]
    [InlineData(Shortcut.GoToMyTasks, "my-tasks")]
    [InlineData(Shortcut.GoToInbox, "inbox")]
    [InlineData(Shortcut.GoToProjects, "projects")]
    [InlineData(Shortcut.GoToTeams, "teams")]
    public async Task G_then_a_letter_goes_to_its_page(Shortcut shortcut, string path)
    {
        BunitNavigationManager navigation = Services.GetRequiredService<BunitNavigationManager>();
        navigation.NavigateTo("/goals");
        Render<MainLayout>();

        await _keyboard.PressAsync(shortcut);

        Assert.Equal(path, navigation.ToBaseRelativePath(navigation.Uri));
    }

    [Theory]
    [InlineData("en", "Open the Filter menu, when no task is open, highlighted or selected", "Follow, or stop following")]
    [InlineData("ar", "فتح قائمة التصفية حين لا تكون أي مهمة مفتوحة أو مميّزة أو محددة", "متابعة أو إلغاء المتابعة")]
    public async Task F_presses_the_Filter_button_and_the_list_names_both_its_uses(string code, string opens, string follows)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        await _keyboard.PressAsync(Shortcut.OpenFilter);

        Assert.Equal(["filter-button"], _elements.Pressed);
        Assert.Equal([opens, follows], shell.FindAll("#shortcut-list .shortcut-line").Where(line => line.QuerySelector("dd")!.TextContent.Trim() == "F").Select(line => line.QuerySelector("dt")!.TextContent));
    }

    [Fact]
    public async Task Slash_opens_the_list_of_the_search_box_and_the_list_opens_by_its_keys()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        await _keyboard.PressAsync(Shortcut.GoToSearch);
        await _keyboard.PressAsync(Shortcut.ShowList);

        Assert.Equal(1, Box.Entered);
        Assert.NotEmpty(shell.FindAll("#command-palette [role=option]"));
        Assert.Equal(["shortcut-list"], _elements.OpenedDialogs);
        Assert.NotNull(shell.Find("dialog#shortcut-list"));
    }

    [Fact]
    public void The_letters_and_signs_are_those_the_switch_stops_and_two_shortcuts_share_a_key_only_where_their_reach_differs()
    {
        Assert.Equal(["/", "?", "Shift j", "Shift k", "ShiftShift", "a", "b", "c", "d", "e", "f", "f", "gh", "gi", "gm", "gp", "gt", "h", "i", "j", "k", "l", "m", "n", "p", "q", "r", "s", "t", "u", "w", "x", "z"], ShortcutKey.ALL.Where(key => key.IsPlainCharacter).Select(key => (key.IsWithShift ? "Shift " : null) + key.After + key.Key).Order(StringComparer.Ordinal));
        Assert.Distinct(ShortcutKey.ALL.Select(key => (key.After, key.Key, key.IsWithControl, key.IsWithShift, key.Reach)));
    }

    [Theory]
    [InlineData("en", "Keyboard shortcuts", "Use letter shortcuts", "Next row", "G then H")]
    [InlineData("ar", "اختصارات لوحة المفاتيح", "استخدام اختصارات الحروف", "الصف التالي", "G ثم H")]
    public void The_account_menu_opens_the_list_with_the_switch_on_top(string code, string title, string letters, string nextRow, string home)
    {
        UseLanguage(code);
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        Assert.Equal("shortcut-list", shell.Find("#account-shortcuts").GetAttribute("commandfor"));
        Assert.Equal(title, shell.Find("#account-shortcuts").TextContent.Trim());
        Assert.Equal("Control+/ ?", shell.Find("#account-shortcuts").GetAttribute("aria-keyshortcuts"));
        Assert.Equal(title, shell.Find("#shortcut-list h2").TextContent);
        Assert.Equal(letters, shell.Find("#shortcut-list .dialog-body > :first-child label").TextContent.Trim());
        Assert.True(shell.Find("#letter-shortcuts").HasAttribute("checked"));
        Assert.Contains(nextRow, shell.FindAll("#shortcut-list dt").Select(words => words.TextContent));
        Assert.Contains(home, shell.FindAll("#shortcut-list dd").Select(keys => Flat(keys.TextContent).Trim()));
        AssertFitsAPhone(shell);
    }

    [Fact]
    public void Turning_the_letters_off_is_kept_on_the_account_stops_them_and_takes_them_out_of_the_hints()
    {
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        Assert.True(_keyboard.HasLetters);
        Assert.Equal("Shortcut: G then M", Plain(shell.Find("a[href=my-tasks]").GetAttribute("title")));
        Assert.Equal("Shortcut: Ctrl+K", Plain(shell.Find("#search-box").GetAttribute("title")));
        Assert.Equal("CtrlK", shell.Find(".search-key").TextContent.Trim());
        Assert.Equal("Control+k /", shell.Find("#search-box").GetAttribute("aria-keyshortcuts"));

        shell.Find("#account-menu").Click();
        Assert.Equal("Control+/ ?", shell.Find("#account-shortcuts").GetAttribute("aria-keyshortcuts"));

        shell.Find("#letter-shortcuts").Change(false);

        Assert.Equal([false], Server.Sent<ILetterShortcutService, bool>(service => service.SaveAsync(default, default)));
        Assert.False(_keyboard.HasLetters);
        Assert.False(shell.Find("a[href=my-tasks]").HasAttribute("title"));
        Assert.Equal("Control+k", shell.Find("#search-box").GetAttribute("aria-keyshortcuts"));
        Assert.Equal(["Shift then Shift", "Q", "/", "?", "G then H", "G then M", "G then I", "G then P", "G then T", "J", "K", "F", "A", "M", "D", "I", "W", "B", "X", "C", "S", "N", "R", "T", "P", "L", "F", "H", "E", "Z", "U", "ShiftJ", "ShiftK"], shell.FindAll(".shortcut-off").Select(keys => Flat(keys.TextContent).Trim()));
        Assert.Equal("Shortcut: Ctrl+/", Plain(shell.Find("#account-shortcuts").GetAttribute("title")));
        Assert.Equal("Control+/", shell.Find("#account-shortcuts").GetAttribute("aria-keyshortcuts"));
    }

    [Fact]
    public void An_account_with_the_letters_off_opens_with_them_off()
    {
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, new SignedInPerson(2, "Omar Haddad", false, HasLetterShortcuts: false), false));

        IRenderedComponent<MainLayout> shell = Render<MainLayout>();

        Assert.False(_keyboard.HasLetters);
        Assert.False(shell.Find("#letter-shortcuts").HasAttribute("checked"));
    }

    [Fact]
    public void On_a_Mac_the_list_and_the_hints_name_Cmd()
    {
        Services.AddSingleton<IBrowserShortcuts>(new StubBrowserShortcuts { IsMac = true });
        IRenderedComponent<MainLayout> shell = Render<MainLayout>();
        shell.Find("#account-menu").Click();

        Assert.Equal("Shortcut: Cmd+/", Plain(shell.Find("#account-shortcuts").GetAttribute("title")));
        Assert.Equal("Meta+/ ?", shell.Find("#account-shortcuts").GetAttribute("aria-keyshortcuts"));
        Assert.Contains("Cmd", shell.FindAll("#shortcut-list kbd").Select(key => key.TextContent));
        Assert.DoesNotContain("Ctrl", shell.FindAll("#shortcut-list kbd").Select(key => key.TextContent));
    }

    [Fact]
    public async Task Leaving_the_shell_stops_listening()
    {
        Render<MainLayout>();
        Assert.True(_keyboard.IsListening);

        await DisposeComponentsAsync();

        Assert.False(_keyboard.IsListening);
    }

    private static string? Plain(string? hint) => hint?.Replace("\u2068", string.Empty, StringComparison.Ordinal).Replace("\u2069", string.Empty, StringComparison.Ordinal);
}
