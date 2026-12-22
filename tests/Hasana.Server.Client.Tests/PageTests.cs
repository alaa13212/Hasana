using Bunit;
using Hasana.Application.About;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Pages;

namespace Hasana.Server.Client.Tests;

public sealed class PageTests : LocalisedContextBase
{
    [Theory]
    [InlineData("en", "Version \u20681.2.3\u2069, schema \u2068Initial\u2069")]
    [InlineData("ar", "الإصدار \u20681.2.3\u2069، المخطط \u2068Initial\u2069")]
    public void The_release_shows_in_the_interface_language(string code, string expected)
    {
        UseLanguage(code);

        IRenderedComponent<ReleaseLine> release = Render<ReleaseLine>();

        Assert.Equal(expected, release.Find("#release").TextContent);
    }

    [Theory]
    [InlineData("en", "Loading…")]
    [InlineData("ar", "جارٍ التحميل…")]
    public void The_release_says_it_is_loading_in_the_interface_language(string code, string expected)
    {
        UseLanguage(code);
        Server.Hold<IAboutService, AboutInfo>(service => service.GetAboutAsync(default));

        IRenderedComponent<ReleaseLine> release = Render<ReleaseLine>();

        Assert.Equal(expected, release.Find("#release").TextContent);
    }

    [Fact]
    public void The_release_stands_on_the_Organisation_settings_page_and_not_on_Home()
    {
        Assert.Empty(Render<Home>().FindAll("#release"));
        Assert.Single(RenderSignedIn<OrganisationSettingsPage>(DefaultServerAnswers.ADMIN).FindAll("#release"));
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
