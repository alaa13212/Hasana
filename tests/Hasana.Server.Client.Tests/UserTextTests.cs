using AngleSharp.Dom;
using Bunit;
using Hasana.Server.Client.Localisation;

namespace Hasana.Server.Client.Tests;

public sealed class UserTextTests : LocalisedContextBase
{
    private const string TYPED = "مراجعة Q4 budget";

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_name_is_isolated_inline_in_its_own_direction(string code)
    {
        UseLanguage(code);

        IRenderedComponent<UserText> text = Render<UserText>(parameters => parameters.Add(component => component.Text, TYPED));

        IElement isolate = text.Find("bdi");
        Assert.Equal("auto", isolate.GetAttribute("dir"));
        Assert.Equal(TYPED, isolate.TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void A_description_is_a_block_in_its_own_direction(string code)
    {
        UseLanguage(code);
        const string description = TYPED + "\nسطر ثانٍ";

        IRenderedComponent<UserText> text = Render<UserText>(parameters => parameters
            .Add(component => component.Text, description)
            .Add(component => component.IsBlock, true));

        IElement block = text.Find("div");
        Assert.Equal("auto", block.GetAttribute("dir"));
        Assert.Equal(description, block.TextContent);
        Assert.Empty(text.FindAll("bdi"));
    }
}
