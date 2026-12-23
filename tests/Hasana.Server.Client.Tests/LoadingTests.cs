using Bunit;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class LoadingTests : LocalisedContextBase
{
    [Theory]
    [InlineData("en", LoadingShape.Lines, "Loading…")]
    [InlineData("en", LoadingShape.Rows, "Loading…")]
    [InlineData("en", LoadingShape.Cards, "Loading…")]
    [InlineData("en", LoadingShape.Overview, "Loading…")]
    [InlineData("ar", LoadingShape.Rows, "جارٍ التحميل…")]
    public void Every_shape_says_it_is_loading_once_and_hides_its_placeholders_from_a_screen_reader(string code, LoadingShape shape, string said)
    {
        UseLanguage(code);

        IRenderedComponent<Loading> loading = Render<Loading>(parameters => parameters.Add(shown => shown.Shape, shape).Add(shown => shown.HasHeading, true));

        Assert.Equal(said, loading.Find("[role=status]").TextContent.Trim());
        Assert.NotEmpty(loading.FindAll("[role=status] > [aria-hidden=true] i"));
        Assert.Empty(loading.FindAll("[role=status] > :not(.sr-only, [aria-hidden=true])"));
    }

    [Fact]
    public void A_list_shows_as_many_rows_as_asked_for()
    {
        UseLanguage("en");

        IRenderedComponent<Loading> loading = Render<Loading>(parameters => parameters.Add(shown => shown.Shape, LoadingShape.Rows).Add(shown => shown.RowCount, 6));

        Assert.Equal(6, loading.FindAll(".placeholder-row").Count);
        Assert.Empty(loading.FindAll(".placeholder-head"));
    }
}
