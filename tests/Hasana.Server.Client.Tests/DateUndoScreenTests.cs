using Bunit;
using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Undo;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class DateUndoScreenTests : LocalisedContextBase
{
    private static readonly DateOnly DUE = new(2026, 12, 21);
    private static readonly DateOnly LATER = new(2026, 12, 28);
    private static readonly Guid TOKEN = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 20, 9, 0, 0, TimeSpan.Zero));

    public DateUndoScreenTests()
    {
        Services.AddSingleton<TimeProvider>(_clock);
        Server.Answer<IOrganisationSettingsService, OrganisationSettings>(service => service.GetAsync(default),
            new OrganisationSettings { DueDateReasonPresets = ["Scope grew"] });
        Server.Answer<ITaskUndoService>(service => service.CloseAsync(default, default));
        Server.Answer<ITaskUndoService>(service => service.UndoAsync(default, default));
        Server.Answer<ITaskDateService>(service => service.GiveDateChangeReasonAsync(default!, default));
    }

    [Theory]
    [InlineData("en", "Due date changed to", "Save reason", "Undo")]
    [InlineData("ar", "تغيّر تاريخ الاستحقاق إلى", "حفظ السبب", "تراجع")]
    public void A_later_due_date_offers_a_reason_and_undo_in_each_language(string code, string moved, string save, string undo)
    {
        UseLanguage(code);

        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));

        Assert.Contains(moved, message.Markup);
        Assert.Contains(Written(LATER), message.Markup);
        Assert.Contains("Ship feature", message.Markup);
        message.WaitForAssertion(() => Assert.Contains("Scope grew", message.Markup));
        Assert.Contains(save, message.Find("#date-undo-reason-form").TextContent);
        Assert.Equal(undo, message.Find("#undo-button").TextContent.Trim());
        AssertFitsAPhone(message);
    }

    [Theory]
    [InlineData("en", "Due date cleared")]
    [InlineData("ar", "أُزيل تاريخ الاستحقاق")]
    public void A_move_that_is_not_later_offers_undo_without_a_reason(string code, string sentence)
    {
        UseLanguage(code);

        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, null));

        Assert.Contains(sentence, message.Markup);
        Assert.Empty(message.FindAll("#date-undo-reason"));
        Assert.Single(message.FindAll("#undo-button"));
    }

    [Theory]
    [InlineData("#undo-button")]
    [InlineData("#undo-close")]
    public void Pressing_a_button_of_the_message_leaves_the_focus_in_the_box_being_typed_in(string button)
    {
        UseLanguage("en");

        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, null));

        Assert.True(message.Find(button).ParentElement!.HasAttribute("blazor:onmousedown:preventdefault"));
    }

    [Theory]
    [InlineData("en", "Assigned to Omar Salem", "Undo")]
    [InlineData("ar", "مسندة إلى Omar Salem", "تراجع")]
    public void An_assignment_offers_undo_in_each_language(string code, string sentence, string undo)
    {
        UseLanguage(code);

        IRenderedComponent<UndoMessage> message = Show(UndoOffer.OfAssignment("Ship feature",
            new AssignmentChangeResult { UndoToken = TOKEN, AssigneeName = "Omar Salem", TeamName = "Engineering" }));

        Assert.Contains(sentence, message.Find("#undo-message [role=status]").TextContent);
        Assert.Contains("Ship feature", message.Markup);
        Assert.Empty(message.FindAll("#date-undo-reason"));
        Assert.Equal(undo, message.Find("#undo-button").TextContent.Trim());
        AssertFitsAPhone(message);
    }

    [Theory]
    [InlineData("en", "Sent to the Intake of Engineering")]
    [InlineData("ar", "أُرسلت إلى طلبات فريق Engineering")]
    public void A_team_assignment_into_Intake_offers_undo_in_each_language(string code, string sentence)
    {
        UseLanguage(code);

        IRenderedComponent<UndoMessage> message = Show(UndoOffer.OfAssignment("Ship feature",
            new AssignmentChangeResult { UndoToken = TOKEN, TeamName = "Engineering", IsInIntake = true }));

        Assert.Contains(sentence, message.Find("#undo-message [role=status]").TextContent);
        Assert.Single(message.FindAll("#undo-button"));
        AssertFitsAPhone(message);
    }

    [Theory]
    [InlineData("en", "Moved", "Kept, now in conflict", "Private task", "You may not change its Due date")]
    [InlineData("ar", "نُقلت", "بقيت، وهي الآن متعارضة", "مهمة خاصة", "لا يمكنك تغيير تاريخ استحقاقها")]
    public void A_move_lists_the_dependents_it_shifted_and_those_it_kept_with_why(string code, string moved, string kept, string privateTask, string noRight)
    {
        UseLanguage(code);
        UndoOffer offer = Moved(DUE, LATER);

        IRenderedComponent<UndoMessage> message = Show(offer with
        {
            Dates = offer.Dates! with
            {
                Shifted = [new ShiftedTask(7, "Ink the hero", new DateMove(DUE, LATER), default)],
                Kept = [new KeptTask(8, null, ShiftKeptReason.NoRight)],
            },
        });

        Assert.Equal(moved, message.Find("#date-undo-shifted p").TextContent);
        Assert.Contains("Ink the hero", message.Find("#date-undo-shifted .shifted-task").TextContent);
        Assert.Contains(Written(LATER), message.Find("#date-undo-shifted .shifted-task").TextContent);
        Assert.Equal(kept, message.Find("#date-undo-kept p").TextContent);
        Assert.Contains(privateTask, message.Find("#date-undo-kept .kept-task").TextContent);
        Assert.Contains(noRight, message.Find("#date-undo-kept .kept-task").TextContent);
        AssertFitsAPhone(message);
    }

    [Theory]
    [InlineData("en", "Dependent tasks moved")]
    [InlineData("ar", "نُقلت المهام التابعة")]
    public void A_new_dependency_that_shifted_tasks_offers_undo_without_a_reason(string code, string sentence)
    {
        UseLanguage(code);

        IRenderedComponent<UndoMessage> message = Show(UndoOffer.OfDates("Ship feature", new DateChangeResult
        {
            UndoToken = TOKEN,
            Shifted = [new ShiftedTask(7, "Ink the hero", new DateMove(DUE, LATER), default)],
        }));

        Assert.Contains(sentence, message.Find("#undo-message [role=status]").TextContent);
        Assert.Empty(message.FindAll("#date-undo-reason"));
    }

    [Theory]
    [InlineData("en", "Dependent tasks now in conflict", "Closed, so it keeps its dates")]
    [InlineData("ar", "مهام تابعة صارت متعارضة", "مغلقة، فتبقى تواريخها")]
    public void A_new_dependency_that_only_met_kept_tasks_lists_them_without_an_undo(string code, string sentence, string closed)
    {
        UseLanguage(code);

        IRenderedComponent<UndoMessage> message = Show(UndoOffer.OfDates("Ship feature", new DateChangeResult
        {
            Kept = [new KeptTask(8, "Ink the hero", ShiftKeptReason.Closed), new KeptTask(null, null, ShiftKeptReason.NoRight)],
        }));

        Assert.Contains(sentence, message.Find("#undo-message [role=status]").TextContent);
        Assert.Equal(2, message.FindAll("#date-undo-kept .kept-task").Count);
        Assert.Contains(closed, message.Find("#date-undo-kept .kept-task").TextContent);
        Assert.Empty(message.FindAll("#undo-button"));
        Assert.Empty(message.FindAll("#date-undo-reason"));
        message.Find("#undo-close").Click();
        Assert.Empty(message.FindAll("#undo-message"));
        AssertFitsAPhone(message);
    }

    [Fact]
    public void The_message_closes_after_ten_seconds_and_reports_it()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));

        _clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Single(message.FindAll("#undo-message"));
        _clock.Advance(TimeSpan.FromSeconds(1));

        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
        Assert.Equal([TOKEN], Closed());
    }

    [Fact]
    public void The_message_stays_while_a_reason_is_typed_and_closes_ten_seconds_after_it_is_saved()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));
        message.Find("#date-undo-reason").FocusIn(new FocusEventArgs());
        message.Find("#due-date-reason-text").Change("Waiting on the vendor");
        message.Find("#date-undo-reason").FocusOut(new FocusEventArgs());

        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(message.FindAll("#undo-message"));
        Assert.Empty(Closed());

        message.Find("#date-undo-reason-form").Submit();

        message.WaitForAssertion(() => Assert.Single(message.FindAll("#date-undo-reason-saved")));
        DateChangeReasonForm sent = Assert.Single(Server.Sent<ITaskDateService, DateChangeReasonForm>(service => service.GiveDateChangeReasonAsync(default!, default)));
        Assert.Equal((TOKEN, "Waiting on the vendor"), (sent.UndoToken, sent.ReasonText));
        _clock.Advance(TimeSpan.FromSeconds(10));
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
        Assert.Equal([TOKEN], Closed());
    }

    [Fact]
    public void Pressing_undo_leaves_the_reason_box_so_that_what_was_typed_there_is_kept()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));

        message.Find("#date-undo-reason").FocusIn(new FocusEventArgs());

        Assert.False(message.Find("#undo-button").ParentElement!.HasAttribute("blazor:onmousedown:preventdefault"));
    }

    [Fact]
    public void Leaving_the_empty_reason_starts_the_ten_seconds_anew()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));
        message.Find("#date-undo-reason").FocusIn(new FocusEventArgs());
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(message.FindAll("#undo-message"));

        message.Find("#date-undo-reason").FocusOut(new FocusEventArgs());
        _clock.Advance(TimeSpan.FromSeconds(10));

        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Fact]
    public void The_message_stays_while_the_pointer_or_the_focus_is_on_it_and_closes_ten_seconds_after_both_left()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));
        _clock.Advance(TimeSpan.FromSeconds(9));

        message.Find("#undo-message").PointerEnter(new PointerEventArgs());
        _clock.Advance(TimeSpan.FromMinutes(1));
        message.Find("#undo-button").FocusIn(new FocusEventArgs());
        message.Find("#undo-message").PointerLeave(new PointerEventArgs());
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Single(message.FindAll("#undo-message"));
        Assert.Empty(Closed());

        message.Find("#undo-button").FocusOut(new FocusEventArgs());
        _clock.Advance(TimeSpan.FromSeconds(9));
        Assert.Single(message.FindAll("#undo-message"));
        _clock.Advance(TimeSpan.FromSeconds(1));

        message.WaitForAssertion(() => Assert.Equal([TOKEN], Closed()));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Fact]
    public void A_message_closed_under_the_pointer_does_not_hold_the_next_one()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));
        message.Find("#undo-message").PointerEnter(new PointerEventArgs());
        message.Find("#undo-close").FocusIn(new FocusEventArgs());
        message.Find("#undo-close").Click();
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));

        Services.GetRequiredService<IUndoOffers>().Offer(Moved(DUE, LATER));
        message.WaitForElement("#undo-message");
        _clock.Advance(TimeSpan.FromSeconds(10));

        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Theory]
    [InlineData("#undo-close", true)]
    [InlineData("#undo-button", false)]
    public void A_message_without_Undo_that_takes_over_stays_only_while_the_focus_is_on_Close(string focused, bool isHeld)
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, null));
        message.Find(focused).FocusIn(new FocusEventArgs());

        Services.GetRequiredService<IUndoOffers>().Offer(UndoOffer.OfWords("Left as it is"));
        message.WaitForAssertion(() => Assert.Contains("Left as it is", message.Markup, StringComparison.Ordinal));
        _clock.Advance(TimeSpan.FromMinutes(1));

        message.WaitForAssertion(() => Assert.Equal(isHeld ? 1 : 0, message.FindAll("#undo-message").Count));
        if (!isHeld)
            return;

        message.Find("#undo-close").FocusOut(new FocusEventArgs());
        _clock.Advance(TimeSpan.FromSeconds(10));
        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
    }

    [Fact]
    public void Closing_by_hand_reports_it_at_once()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));

        message.Find("#undo-close").Click();

        message.WaitForAssertion(() => Assert.Equal([TOKEN], Closed()));
        Assert.Empty(message.FindAll("#undo-message"));
    }

    [Fact]
    public void Undo_takes_the_move_back_and_closes_the_message()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));

        message.Find("#undo-button").Click();

        message.WaitForAssertion(() => Assert.Empty(message.FindAll("#undo-message")));
        Assert.Equal([TOKEN], Server.Sent<ITaskUndoService, Guid>(service => service.UndoAsync(default, default)));
        _clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Empty(Closed());
    }

    [Theory]
    [InlineData("en", "The task has changed since")]
    [InlineData("ar", "تغيّرت المهمة منذ ذلك الحين")]
    public void A_refused_undo_says_why_and_the_message_still_closes(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<ITaskUndoService>(service => service.UndoAsync(default, default), Refusal.UndoChangedSince);
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));

        message.Find("#undo-button").Click();

        message.WaitForAssertion(() => Assert.Contains(words, message.Markup));
        _clock.Advance(TimeSpan.FromSeconds(10));
        message.WaitForAssertion(() => Assert.Equal([TOKEN], Closed()));
    }

    [Fact]
    public void A_second_move_takes_the_place_of_the_first_which_is_reported_closed()
    {
        IRenderedComponent<UndoMessage> message = Show(Moved(DUE, LATER));
        Guid second = Guid.Parse("22222222-2222-2222-2222-222222222222");

        Services.GetRequiredService<IUndoOffers>().Offer(UndoOffer.OfDates("Other task", Moved(DUE, LATER).Dates! with { UndoToken = second }));

        message.WaitForAssertion(() => Assert.Contains("Other task", message.Markup));
        Assert.Equal([TOKEN], Closed());
    }

    private IRenderedComponent<UndoMessage> Show(UndoOffer offer)
    {
        IRenderedComponent<UndoMessage> message = Render<UndoMessage>();
        Services.GetRequiredService<IUndoOffers>().Offer(offer);
        message.WaitForElement("#undo-message");
        return message;
    }

    private IReadOnlyList<Guid> Closed() => Server.Sent<ITaskUndoService, Guid>(service => service.CloseAsync(default, default));

    private static UndoOffer Moved(DateOnly? from, DateOnly? to) =>
        UndoOffer.OfDates("Ship feature", new DateChangeResult { UndoToken = TOKEN, Due = new DateMove(from, to) });
}
