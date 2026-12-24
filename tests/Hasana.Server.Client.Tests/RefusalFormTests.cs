using Bunit;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Tests;

public sealed class RefusalFormTests : LocalisedContextBase
{
    private readonly NameForm _form = new() { Name = "Huda" };
    private readonly List<NameForm> _sent = new();

    public RefusalFormTests() => UseLanguage("en");

    [Fact]
    public void An_answer_is_checked_as_soon_as_it_changes()
    {
        IRenderedComponent<NameFormHost> host = Render(Accept);

        host.Find("#name").Change("   ");
        Assert.NotEmpty(host.Find("#name-refusal").TextContent);
        Assert.Equal("true", host.Find("#name").GetAttribute("aria-invalid"));

        host.Find("#name").Change("Huda Al-Harbi");
        Assert.Empty(host.FindAll("#name-refusal"));
        Assert.Null(host.Find("#name").GetAttribute("aria-invalid"));
    }

    [Fact]
    public void Answers_that_fail_a_rule_are_never_sent()
    {
        _form.Name = string.Empty;
        IRenderedComponent<NameFormHost> host = Render(Accept);

        host.Find("form").Submit();

        Assert.Empty(_sent);
        Assert.NotEmpty(host.Find("#name-refusal").TextContent);
    }

    [Fact]
    public void Submit_waits_while_the_answers_are_on_their_way()
    {
        TaskCompletionSource answer = new();
        IRenderedComponent<NameFormHost> host = Render(_ => answer.Task);

        host.Find("form").Submit();
        Assert.True(host.Find("button[type=submit]").HasAttribute("disabled"));

        answer.SetResult();
        host.WaitForAssertion(() => Assert.False(host.Find("button[type=submit]").HasAttribute("disabled")));
    }

    [Fact]
    public void A_refusal_about_no_single_answer_shows_for_the_whole_form_until_an_answer_changes()
    {
        IRenderedComponent<NameFormHost> host = Render(_ => throw new RefusedException(Refusal.WrongEmailOrPassword));

        host.Find("form").Submit();
        Assert.Empty(host.FindAll("#name-refusal"));
        Assert.NotEmpty(host.Find("[role=alert]").TextContent);

        host.Find("#name").Change("Huda Al-Harbi");
        Assert.Empty(host.FindAll("[role=alert]"));
    }

    [Fact]
    public void A_refusal_stays_when_the_answer_changed_during_the_press_that_sent_it()
    {
        IRenderedComponent<NameFormHost> host = Render(_ => throw new RefusedException(Refusal.WrongEmailOrPassword));
        host.Find("form").MouseDown();
        host.Find("#name").Change("Huda Al-Harbi");

        host.Find("form").Submit();
        host.Find("form").MouseUp();

        Assert.NotEmpty(host.Find("[role=alert]").TextContent);
    }

    [Theory]
    [InlineData("release")]
    [InlineData("leave")]
    [InlineData("drag")]
    [InlineData("menu")]
    [InlineData("key")]
    [InlineData("input")]
    public void A_mark_waits_for_the_press_to_end_in_whichever_way(string ending)
    {
        IRenderedComponent<NameFormHost> host = Render(Accept);
        host.Find("form").MouseDown();
        host.Find("#name").Change("   ");
        Assert.Empty(host.FindAll("#name-refusal"));

        End();

        Assert.NotEmpty(host.Find("#name-refusal").TextContent);
        host.Find("#name").Change("Huda");
        Assert.Empty(host.FindAll("#name-refusal"));

        void End()
        {
            switch (ending)
            {
                case "release":
                    host.Find("#name").MouseUp();
                    break;
                case "leave":
                    host.Find("form").MouseLeave();
                    break;
                case "drag":
                    host.Find("#name").DragEnd();
                    break;
                case "menu":
                    host.Find("#name").ContextMenu();
                    break;
                case "key":
                    host.Find("#name").KeyDown("Tab");
                    break;
                default:
                    host.Find("#name").Input("a");
                    break;
            }
        }
    }

    private Task Accept(NameForm form)
    {
        _sent.Add(form);
        return Task.CompletedTask;
    }

    private IRenderedComponent<NameFormHost> Render(Func<NameForm, Task> send) =>
        Render<NameFormHost>(parameters => parameters
            .Add(host => host.Form, _form)
            .Add(host => host.Send, send));
}
