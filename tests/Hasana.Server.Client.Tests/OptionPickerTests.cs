using Bunit;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class OptionPickerTests : BunitContext
{
    private static readonly IReadOnlyList<int> DAYS = [1, 2, 3];

    [Fact]
    public void Shows_the_label_each_option_and_the_current_value()
    {
        IRenderedComponent<OptionPicker<int>> picker = Render<OptionPicker<int>>(parameters => parameters
            .Add(component => component.Items, DAYS)
            .Add(component => component.Value, 2)
            .Add(component => component.Label, "Days")
            .Add(component => component.ItemText, day => $"{day} days"));

        Assert.Equal("Days", picker.Find(".label").TextContent);
        Assert.Equal(["1 days", "2 days", "3 days"], picker.FindAll("option").Select(option => option.TextContent));
        Assert.Equal("1", picker.Find("select").GetAttribute("value"));
    }

    [Fact]
    public void Picking_an_option_reports_its_item()
    {
        int picked = 0;
        IRenderedComponent<OptionPicker<int>> picker = Render<OptionPicker<int>>(parameters => parameters
            .Add(component => component.Items, DAYS)
            .Add(component => component.Value, 1)
            .Add(component => component.Label, "Days")
            .Add(component => component.ItemText, day => day.ToString())
            .Add(component => component.ValueChanged, day => picked = day));

        picker.Find("select").Change("2");

        Assert.Equal(3, picked);
    }
}
