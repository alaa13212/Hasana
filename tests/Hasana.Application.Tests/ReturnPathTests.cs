using Hasana.Application.SignIn;

namespace Hasana.Application.Tests;

public sealed class ReturnPathTests
{
    [Theory]
    [InlineData("/projects/1?task=1", "/projects/1?task=1")]
    [InlineData("/search?words=%D9%87%D8%AF%D9%89#top", "/search?words=%D9%87%D8%AF%D9%89#top")]
    [InlineData("/", "/")]
    public void A_path_inside_Hasana_is_followed_with_its_query_and_fragment(string path, string followed) => Assert.Equal(followed, ReturnPath.Read(path));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("projects/1")]
    [InlineData("https://elsewhere.example/")]
    [InlineData("//elsewhere.example/")]
    [InlineData("/\\elsewhere.example/")]
    [InlineData("/.//elsewhere.example/")]
    [InlineData("/projects/..//elsewhere.example/")]
    [InlineData("javascript:alert(1)")]
    public void A_path_that_leads_out_of_Hasana_is_not_followed(string? path) => Assert.Null(ReturnPath.Read(path));

    [Fact]
    public void A_path_longer_than_the_limit_is_not_followed() => Assert.Null(ReturnPath.Read("/" + new string('a', ReturnPath.MAX_LENGTH)));
}
