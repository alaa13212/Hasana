using Bunit;
using Hasana.Application.Refusals;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Offline;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class RefusalFormTests : LocalisedContextBase
{
    private readonly NameForm _form = new() { Name = "Huda" };
    private readonly List<NameForm> _sent = new();
    private readonly StubBrowserElements _elements = new();
    private readonly FakeTimeProvider _clock = new();

    public RefusalFormTests()
    {
        UseLanguage("en");
        Services.AddSingleton<IBrowserElements>(_elements);
        Services.AddSingleton<TimeProvider>(_clock);
    }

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

    [Theory]
    [InlineData("")]
    [InlineData("Huda")]
    public void A_refused_submit_goes_to_what_was_refused(string name)
    {
        _form.Name = name;
        IRenderedComponent<NameFormHost> host = Render(_ => throw new RefusedException(Refusal.WrongEmailOrPassword));

        host.Find("form").Submit();

        Assert.Equal(host.Find("form").Id, Assert.Single(_elements.RefusalsGoneTo));
        Assert.NotEmpty(host.FindAll("form [data-refusal]"));
    }

    [Fact]
    public void Accepted_answers_and_ones_checked_while_typing_leave_the_focus_where_it_is()
    {
        IRenderedComponent<NameFormHost> host = Render(Accept);

        host.Find("#name").Change("   ");
        host.Find("#name").Change("Huda");
        host.Find("form").Submit();

        Assert.Empty(_elements.RefusalsGoneTo);
    }

    [Fact]
    public async Task A_refusal_for_no_connection_goes_once_there_is_one_and_what_was_typed_stays_unsent()
    {
        IConnection connection = Services.GetRequiredService<IConnection>();
        int sentCount = 0;
        IRenderedComponent<NameFormHost> host = Render(_ =>
        {
            sentCount++;
            connection.Lose();
            throw new RefusedException(Refusal.NoConnection);
        });
        host.Find("#name").Change("Huda Al-Harbi");
        host.Find("form").Submit();
        Assert.NotEmpty(host.FindAll("[role=alert]"));

        await host.InvokeAsync(connection.Answer);

        Assert.Empty(host.FindAll("[role=alert]"));
        Assert.Equal(("Huda Al-Harbi", 1), (host.Find("#name").GetAttribute("value"), sentCount));
        Assert.Equal(host.Find("form").Id, Assert.Single(_elements.RefusalsLeft));
    }

    [Fact]
    public void A_refusal_for_no_connection_while_there_is_one_goes_once_it_could_be_read()
    {
        IRenderedComponent<NameFormHost> host = Render(_ => throw new RefusedException(Refusal.NoConnection));
        host.Find("form").Submit();

        _clock.Advance(ConnectionReturn.TIME_TO_READ - TimeSpan.FromSeconds(1));
        Assert.NotEmpty(host.FindAll("[role=alert]"));

        _clock.Advance(TimeSpan.FromSeconds(1));
        host.WaitForAssertion(() => Assert.Empty(host.FindAll("[role=alert]")));
    }

    [Fact]
    public void Who_types_on_while_the_answers_are_on_their_way_keeps_the_focus_until_they_send_again()
    {
        TaskCompletionSource answer = new();
        IRenderedComponent<NameFormHost> host = Render(_ => answer.Task);
        host.Find("form").Submit();

        host.Find("#name").Input("Huda A");
        answer.SetException(new RefusedException(Refusal.WrongEmailOrPassword));
        host.WaitForAssertion(() => Assert.NotEmpty(host.FindAll("[role=alert]")));
        Assert.Empty(_elements.RefusalsGoneTo);

        host.Find("form").Submit();
        host.WaitForAssertion(() => Assert.Single(_elements.RefusalsGoneTo));
    }

    [Fact]
    public async Task Another_refusal_stays_when_the_connection_comes_back()
    {
        IConnection connection = Services.GetRequiredService<IConnection>();
        IRenderedComponent<NameFormHost> host = Render(_ => throw new RefusedException(Refusal.WrongEmailOrPassword));
        host.Find("form").Submit();

        await host.InvokeAsync(connection.Lose);
        await host.InvokeAsync(connection.Answer);

        Assert.NotEmpty(host.FindAll("[role=alert]"));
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
