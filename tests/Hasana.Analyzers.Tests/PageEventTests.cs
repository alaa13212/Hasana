namespace Hasana.Analyzers.Tests;

/// <summary>Clicks and other events of a page that a client test starts without awaiting them.</summary>
public sealed class PageEventTests
{
    private const string ID = "HSN0035";

    private const string BUNIT = """
        using System.Collections.Generic;
        using System.Threading.Tasks;

        namespace AngleSharp.Dom
        {
            public interface IElement
            {
                IElement QuerySelector(string selector);
            }
        }

        namespace Bunit
        {
            using AngleSharp.Dom;

            public interface IRenderedComponent
            {
                IElement Find(string selector);
            }

            public static class RenderedComponentWaitForHelperExtensions
            {
                public static IElement WaitForElement(this IRenderedComponent page, string selector) => page.Find(selector);

                public static IReadOnlyList<IElement> WaitForElements(this IRenderedComponent page, string selector) => [page.Find(selector)];

                public static IRenderedComponent WaitForComponent(this IRenderedComponent page) => page;
            }

            public static class EventHandlerDispatchExtensions
            {
                public static void Click(this IElement element)
                {
                }

                public static Task ClickAsync(this IElement element) => Task.CompletedTask;

                public static void Change<T>(this IElement element, T value)
                {
                }

                public static Task ChangeAsync<T>(this IElement element, T value) => Task.CompletedTask;
            }

            public static class TriggerEventDispatchExtensions
            {
                public static void TriggerEvent(this IElement element, string name)
                {
                }

                public static Task TriggerEventAsync(this IElement element, string name) => Task.CompletedTask;
            }
        }
        """;

    [Theory]
    [InlineData("page.WaitForElement(\"#save\").Click();")]
    [InlineData("page.WaitForElement(\"#name\").Change(\"Launch\");")]
    [InlineData("page.WaitForElement(\"#save\").TriggerEvent(\"onpaste\");")]
    [InlineData("page.WaitForElements(\"button\")[0].Click();")]
    [InlineData("page.WaitForElements(\"button\").First().Click();")]
    [InlineData("page.WaitForElement(\"#menu\").QuerySelector(\"button\")!.Click();")]
    [InlineData("page.WaitForComponent().Find(\"#save\").Click();")]
    [InlineData("EventHandlerDispatchExtensions.Click(page.WaitForElement(\"#save\"));")]
    [InlineData("WaitForSave(page).Click();")]
    [InlineData("IElement save = page.WaitForElement(\"#save\"); save.Click();")]
    [InlineData("System.Action press = () => page.WaitForElement(\"#save\").Click(); press();")]
    public Task An_event_on_an_element_waited_for_is_awaited(string statements) => AssertRaisedAsync(statements, ID);

    [Theory]
    [InlineData("page.Find(\"#save\").ClickAsync();")]
    [InlineData("_ = page.Find(\"#save\").ClickAsync();")]
    [InlineData("_ = page.Find(\"#name\").ChangeAsync(\"Launch\");")]
    public Task The_task_of_an_event_is_not_dropped(string statements) => AssertRaisedAsync(statements, ID);

    [Theory]
    [InlineData("await page.WaitForElement(\"#save\").ClickAsync();")]
    [InlineData("Task saving = page.WaitForElement(\"#save\").ClickAsync(); await saving;")]
    [InlineData("await page.Find(\"#save\").ClickAsync();")]
    [InlineData("page.Find(\"#save\").Click();")]
    [InlineData("page.WaitForElement(\"#save\"); page.Find(\"#save\").Click();")]
    [InlineData("IRenderedComponent dialog = page.WaitForComponent(); dialog.Find(\"#save\").Click();")]
    public Task Other_events_are_left_alone(string statements) => AssertRaisedAsync(statements);

    [Fact]
    public async Task What_other_libraries_call_a_click_is_left_alone()
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Presses.cs", """
            namespace Sample;

            public sealed class Presses
            {
                public Presses WaitForElement() => this;

                public void Click() => WaitForElement().Click();
            }
            """));

        Assert.Empty(ids);
    }

    private static async Task AssertRaisedAsync(string statements, params string[] expected)
    {
        string test = $$"""
            using System.Linq;
            using System.Threading.Tasks;
            using AngleSharp.Dom;
            using Bunit;

            namespace Sample;

            public sealed class Screen
            {
                public async Task PressAsync(IRenderedComponent page)
                {
                    await Task.Yield();
                    {{statements}}
                }

                private static IElement WaitForSave(IRenderedComponent page) => page.Find("#save");
            }
            """;

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Screen.cs", test), ("Bunit/Bunit.cs", BUNIT));

        Assert.Equal(expected, ids.Where(id => id == ID));
    }
}
