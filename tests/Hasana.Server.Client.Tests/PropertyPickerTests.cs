using Bunit;
using Hasana.Server.Client.Components;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Hasana.Server.Client.Tests;

public sealed class PropertyPickerTests : LocalisedContextBase
{
    private static readonly string[] PEOPLE = ["Sara Nasser", "Huda Karim", "Omar Salem"];

    private string? _picked;

    [Fact]
    public void Typing_narrows_the_options_by_their_words_and_their_group_and_Enter_picks_the_first()
    {
        UseLanguage("en");
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);
        Assert.Equal(["Art", "Design"], picker.FindAll(".picker-group").Select(group => group.TextContent));

        picker.Find("#person-search").Input("design");
        Assert.Equal(["Omar Salem"], Offered(picker));
        picker.Find("#person-search").Input("hUDa");
        Assert.Equal(["Huda Karim"], Offered(picker));
        picker.Find("#person-search").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal("Huda Karim", _picked);
        Assert.Empty(picker.FindAll("#person-options"));
    }

    [Theory]
    [InlineData("en", "Nothing matches “zz”.")]
    [InlineData("ar", "لا شيء يطابق «zz».")]
    public void A_search_that_finds_nobody_says_so_and_Enter_picks_nothing(string code, string none)
    {
        UseLanguage(code);
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);

        picker.Find("#person-search").Input("zz");
        picker.Find("#person-search").KeyDown(new KeyboardEventArgs { Key = "Enter" });

        Assert.Equal(none, picker.Find("#person-none").TextContent);
        Assert.Null(_picked);
        AssertFitsAPhone(picker);
    }

    [Fact]
    public void Escape_closes_the_options_and_picks_nothing()
    {
        UseLanguage("en");
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: false);
        Assert.Empty(picker.FindAll("#person-search"));

        picker.Find("#person-options").KeyDown(new KeyboardEventArgs { Key = "Escape" });

        Assert.Empty(picker.FindAll("#person-options"));
        Assert.Equal("false", picker.Find("#person").GetAttribute("aria-expanded"));
        Assert.Null(_picked);
    }

    [Fact]
    public void Enter_in_the_search_box_does_not_also_click_the_button_that_gets_focus_back()
    {
        UseLanguage("en");
        BunitJSModuleInterop keyboard = JSInterop.SetupModule("./js/keyboard.js");
        IRenderedComponent<PropertyPicker<string>> picker = Open(isSearched: true);

        JSRuntimeInvocation call = keyboard.VerifyInvoke("preventKeyDefaults", 2)[1];

        Assert.Equal(picker.Find("#person-search").GetAttribute("blazor:elementReference"), Assert.IsType<ElementReference>(call.Arguments[0]).Id);
        Assert.Equal(["Enter"], Assert.IsAssignableFrom<IEnumerable<string>>(call.Arguments[1]));
    }

    private static IEnumerable<string> Offered(IRenderedComponent<PropertyPicker<string>> picker) => picker.FindAll(".picker-option").Select(option => option.TextContent.Trim());

    private IRenderedComponent<PropertyPicker<string>> Open(bool isSearched)
    {
        IRenderedComponent<PropertyPicker<string>> picker = Render<PropertyPicker<string>>(parameters => parameters
            .Add(shown => shown.Id, "person")
            .Add(shown => shown.Label, "Assignee")
            .Add(shown => shown.Items, PEOPLE)
            .Add(shown => shown.ItemText, person => person)
            .Add(shown => shown.GroupText, person => person == "Omar Salem" ? "Design" : "Art")
            .Add(shown => shown.SearchLabel, isSearched ? "Find a person" : null)
            .Add(shown => shown.Value, "Sara Nasser")
            .Add(shown => shown.ValueChanged, person => _picked = person));
        picker.Find("#person").Click();
        return picker;
    }
}
