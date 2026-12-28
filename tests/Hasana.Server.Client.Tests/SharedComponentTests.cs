using Bunit;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class SharedComponentTests : LocalisedContextBase
{
    private static readonly IReadOnlyList<string> NAMES = ["Huda", "Omar"];

    [Fact]
    public async Task An_action_button_stays_disabled_until_its_action_finishes()
    {
        TaskCompletionSource running = new();
        IRenderedComponent<ActionButton> button = Render<ActionButton>(parameters => parameters
            .Add(component => component.Text, "Resend")
            .Add(component => component.OnClick, () => running.Task));

        Task click = button.Find("button").ClickAsync(new());

        Assert.True(button.Find("button").HasAttribute("disabled"));
        running.SetResult();
        await click;
        Assert.False(button.Find("button").HasAttribute("disabled"));
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_refusal_alert_explains_the_refusal_and_shows_nothing_without_one(string code)
    {
        UseLanguage(code);

        IRenderedComponent<RefusalAlert> alert = Render<RefusalAlert>(parameters => parameters.Add(component => component.Refusal, Refusal.WrongEmailOrPassword));
        IRenderedComponent<RefusalAlert> none = Render<RefusalAlert>();

        Assert.NotEmpty(alert.Find("[role=alert]").TextContent);
        Assert.Empty(none.Markup.Trim());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void An_item_list_shows_loading_then_its_rows_or_its_empty_words(string code)
    {
        UseLanguage(code);

        IRenderedComponent<ItemList<string>> loading = RenderList(null);
        IRenderedComponent<ItemList<string>> empty = RenderList([]);
        IRenderedComponent<ItemList<string>> full = RenderList(NAMES);

        Assert.NotEmpty(loading.Find("[role=status]").TextContent.Trim());
        Assert.Equal("Nobody yet", empty.Find("p").TextContent);
        Assert.Equal(["Huda", "Omar"], full.FindAll("li").Select(row => row.TextContent));
        Assert.Equal("person-Omar", full.FindAll("li")[1].Id);
        AssertFitsAPhone(full);
    }

    [Fact]
    public void Every_item_of_a_list_may_have_a_row_before_it()
    {
        IRenderedComponent<ItemList<string>> list = Render<ItemList<string>>(parameters => parameters
            .Add(component => component.Items, NAMES)
            .Add(component => component.EmptyText, "Nobody yet")
            .Add(component => component.ItemKey, name => name)
            .Add(component => component.BeforeItem, name => builder => builder.AddContent(0, $"Before {name}"))
            .Add(component => component.ItemTemplate, name => builder => builder.AddContent(0, name)));

        list.Render(parameters => parameters.Add(component => component.Items, NAMES.Reverse().ToList()));

        Assert.Equal(["Before Omar", "Omar", "Before Huda", "Huda"], list.FindAll("li").Select(row => row.TextContent));
    }

    private IRenderedComponent<ItemList<string>> RenderList(IReadOnlyList<string>? items) =>
        Render<ItemList<string>>(parameters => parameters
            .Add(component => component.Items, items)
            .Add(component => component.EmptyText, "Nobody yet")
            .Add(component => component.ItemId, name => $"person-{name}")
            .Add(component => component.ItemTemplate, name => builder => builder.AddContent(0, name)));
}
