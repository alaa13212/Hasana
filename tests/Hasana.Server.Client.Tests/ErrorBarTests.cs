using Bunit;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests;

public sealed class ErrorBarTests : LocalisedContextBase
{
    [Theory]
    [InlineData("en", "Something went wrong. Reload the page to go on.", "Reload", "Close")]
    [InlineData("ar", "حدث خطأ ما. أعد تحميل الصفحة للمتابعة.", "إعادة التحميل", "إغلاق")]
    public void The_error_bar_speaks_the_readers_language(string code, string words, string reload, string close)
    {
        UseLanguage(code);

        IRenderedComponent<ErrorBar> bar = Render<ErrorBar>();

        Assert.Equal(words, bar.Find("[role=alert] > span").TextContent);
        Assert.Equal(reload, bar.Find("a.reload").TextContent);
        Assert.Equal(close, bar.Find("button.dismiss").GetAttribute("aria-label"));
        AssertFitsAPhone(bar);
    }
}
