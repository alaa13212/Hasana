using Bunit;
using Hasana.Application.About;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class PageTests : LocalisedContextBase
{
    [Theory]
    [InlineData("en", "Version 1.2.3, schema Initial")]
    [InlineData("ar", "الإصدار 1.2.3، المخطط Initial")]
    public void Home_shows_the_release_in_its_language(string code, string expected)
    {
        UseLanguage(code);

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(expected, home.Find("#release").TextContent);
    }

    [Theory]
    [InlineData("en", "Loading…")]
    [InlineData("ar", "جارٍ التحميل…")]
    public void Home_says_it_is_loading_in_its_language(string code, string expected)
    {
        UseLanguage(code);
        Server.Hold<IAboutService, AboutInfo>(service => service.GetAboutAsync(default));

        IRenderedComponent<Home> home = Render<Home>();

        Assert.Equal(expected, home.Find("#release").TextContent);
    }

    [Theory]
    [InlineData("en", "Not found")]
    [InlineData("ar", "الصفحة غير موجودة")]
    public void Not_found_speaks_its_language(string code, string expected)
    {
        UseLanguage(code);

        IRenderedComponent<NotFound> notFound = Render<NotFound>();

        Assert.Equal(expected, notFound.Find("h1").TextContent);
    }
}
