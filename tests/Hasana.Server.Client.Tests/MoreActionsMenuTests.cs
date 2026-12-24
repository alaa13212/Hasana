using AngleSharp.Dom;
using Bunit;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class MoreActionsMenuTests : LocalisedContextBase
{
    private const string BUTTON = "#rig-button";
    private const string MENU = "#rig-menu";

    private bool _isOpen;
    private IRenderedComponent<MoreActionsMenu>? _menu;

    [Theory]
    [InlineData("en", "Rig", "More actions for \u2068Rig\u2069")]
    [InlineData("ar", "Rig", "مزيد من الإجراءات على \u2068Rig\u2069")]
    [InlineData("en", null, "More actions")]
    public void The_button_names_what_the_menu_acts_on_and_opens_a_menu_over_the_page(string code, string? name, string label)
    {
        UseLanguage(code);
        IRenderedComponent<MoreActionsMenu> menu = Show(name);
        IElement button = menu.Find(BUTTON);

        Assert.Equal((label, "false", "rig-menu"), (button.GetAttribute("aria-label"), button.GetAttribute("aria-expanded"), button.GetAttribute("popovertarget")));
        Assert.True(menu.Find(MENU).HasAttribute("popover"));
        Assert.Empty(menu.Find(MENU).Children);
        button.Click();

        Assert.True(_isOpen);
        Assert.Equal("true", menu.Find(BUTTON).GetAttribute("aria-expanded"));
        Assert.Equal(name, menu.FindAll($"{MENU} .sheet-menu-name").SingleOrDefault()?.TextContent);
        Assert.Single(menu.FindAll("#act"));
        AssertFitsAPhone(menu);
    }

    [Fact]
    public void The_menu_follows_the_browser_closing_it()
    {
        UseLanguage("en");
        IRenderedComponent<MoreActionsMenu> menu = Show(null);
        menu.Find(BUTTON).Click();

        menu.Find(MENU).TriggerEvent("onmenutoggle", new MenuToggleEventArgs { IsOpen = true });
        Assert.True(_isOpen);
        menu.Find(MENU).TriggerEvent("onmenutoggle", new MenuToggleEventArgs { IsOpen = false });

        Assert.False(_isOpen);
        Assert.Empty(menu.FindAll("#act"));
    }

    private IRenderedComponent<MoreActionsMenu> Show(string? name)
    {
        return _menu = Render<MoreActionsMenu>(parameters => parameters
            .Add(shown => shown.Id, "rig")
            .Add(shown => shown.Name, name)
            .Add(shown => shown.IsOpen, false)
            .Add(shown => shown.IsOpenChanged, isOpen =>
            {
                _isOpen = isOpen;
                _menu!.Render(again => again.Add(shown => shown.IsOpen, isOpen));
            })
            .Add(shown => shown.ChildContent, "<button id=\"act\">Act</button>"));
    }
}
