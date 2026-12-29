using Bunit;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class InvitesPageTests : LocalisedContextBase
{
    private static readonly DateTimeOffset EXPIRES = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    private readonly StubBrowserElements _elements = new();

    public InvitesPageTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        FakeTimeProvider browserClock = new();
        browserClock.SetLocalTimeZone(TimeZoneInfo.FindSystemTimeZoneById("Asia/Riyadh"));
        Services.AddSingleton<TimeProvider>(browserClock);
    }

    [Theory]
    [InlineData("en", "Invite people", "Name", "Send invite", "Expires 15 Dec", "Resend")]
    [InlineData("ar", "دعوة الأشخاص", "الاسم", "إرسال الدعوة", "تنتهي في", "إعادة الإرسال")]
    public void Invites_speak_their_language(string code, string title, string name, string send, string expires, string resend)
    {
        UseLanguage(code);
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "سارة", "sara@alnoor.example", EXPIRES, false, false)]);

        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(name, page.Find("label[for=invite-name]").TextContent);
        Assert.Equal(send, page.Find("button[type=submit]").TextContent);
        Assert.Contains(expires, page.Find("#invite-7").TextContent);
        Assert.Equal(resend, page.Find("#invite-7 button").TextContent);
    }

    [Fact]
    public void The_browser_never_fills_in_the_invited_persons_email()
    {
        UseLanguage("en");
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        Assert.Equal("off", page.Find("#invite-email").GetAttribute("autocomplete"));
    }

    [Fact]
    public void Without_email_the_admin_is_told_to_copy_the_link()
    {
        UseLanguage("en");
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-name").Change("Omar Haddad");
        page.Find("#invite-email").Change("omar@alnoor.example");
        page.Find("form").Submit();

        InviteForm sent = Assert.Single(Server.Sent<IInviteService, InviteForm>(service => service.InviteAsync(default!, default)));
        Assert.Equal(("Omar Haddad", "omar@alnoor.example"), (sent.Name, sent.Email));
        Assert.Contains("not emailed", page.Find("#sent-invite").TextContent);
        Assert.Equal("Omar Haddad", page.Find("#sent-invite bdi").TextContent);
        Assert.Equal($"http://localhost/invite/{DefaultServerAnswers.TOKEN}", page.Find("#invite-link").GetAttribute("value"));
    }

    [Fact]
    public void With_email_the_admin_is_told_it_was_emailed_and_can_still_copy_the_link()
    {
        UseLanguage("en");
        Server.Answer<IInviteService, SentInvite>(service => service.InviteAsync(default!, default), new SentInvite(1, "Omar Haddad", DefaultServerAnswers.TOKEN, true));
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-name").Change("Omar Haddad");
        page.Find("#invite-email").Change("omar@alnoor.example");
        page.Find("form").Submit();

        Assert.Contains("The invite was emailed.", page.Find("#sent-invite").TextContent);
        page.Find("#invite-link-copy").Click();
        Assert.Equal("Copied", page.Find("#invite-link-copy").TextContent.Trim());
    }

    [Theory]
    [InlineData("en", "Is the invite for this person?", "is the email of", "Confirm that the invite is for them.")]
    [InlineData("ar", "هل الدعوة موجّهة إلى هذا الشخص؟", "هو البريد الإلكتروني لحساب", "أكّد أن الدعوة موجّهة إليه.")]
    public void An_email_of_someone_who_signs_in_with_the_provider_is_invited_only_once_the_admin_confirms_whom_it_is_for(string code, string title, string words, string refusal)
    {
        UseLanguage(code);
        Server.Fault<IInviteService>(service => service.InviteAsync(default!, default), new UnconfirmedInviteException(new PersonSummary(12, "Sara Al-Qahtani", "sara@alnoor.example")));
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();
        page.Find("#invite-name").Change("Salem Nasser");
        page.Find("#invite-email").Change("Sara@alnoor.example");

        page.Find("form").Submit();

        Assert.Null(Assert.Single(SentForms()).ConfirmedPersonId);
        Assert.Equal(["confirm-invite"], _elements.OpenedDialogs);
        Assert.Equal(title, page.Find("#confirm-invite-title").TextContent);
        Assert.Contains(words, page.Find("#confirm-invite p").TextContent);
        Assert.Equal(["sara@alnoor.example", "Sara Al-Qahtani"], page.FindAll("#confirm-invite bdi").Select(name => name.TextContent));
        Assert.Contains(refusal, page.Find("#invite").TextContent);
        Assert.Empty(page.FindAll("#sent-invite"));
        AssertFitsAPhone(page);

        Server.Answer<IInviteService, SentInvite>(service => service.InviteAsync(default!, default), new SentInvite(1, "Sara Al-Qahtani", DefaultServerAnswers.TOKEN, false));
        page.Find("#confirm-invite-send").Click();

        InviteForm confirmed = SentForms()[^1];
        Assert.Equal((12L, "sara@alnoor.example"), (confirmed.ConfirmedPersonId, confirmed.Email));
        Assert.Equal("Sara Al-Qahtani", page.Find("#sent-invite bdi").TextContent);
        Assert.DoesNotContain(refusal, page.Find("#invite").TextContent);
        Assert.Equal((string.Empty, string.Empty), (page.Find("#invite-name").GetAttribute("value") ?? string.Empty, page.Find("#invite-email").GetAttribute("value") ?? string.Empty));
    }

    [Fact]
    public void A_confirmed_invite_whose_person_changed_says_so_and_is_not_shown_as_sent()
    {
        UseLanguage("en");
        Server.Fault<IInviteService>(service => service.InviteAsync(default!, default), new UnconfirmedInviteException(new PersonSummary(12, "Sara Al-Qahtani", "sara@alnoor.example")));
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();
        page.Find("#invite-name").Change("Salem Nasser");
        page.Find("#invite-email").Change("sara@alnoor.example");
        page.Find("form").Submit();
        Server.Refuse<IInviteService>(service => service.InviteAsync(default!, default), Refusal.InvitedPersonChanged);

        page.Find("#confirm-invite-send").Click();

        Assert.StartsWith("The person you confirmed no longer has this email", page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#sent-invite"));
    }

    [Fact]
    public void An_expired_invite_says_so_and_can_be_resent()
    {
        UseLanguage("en");
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, true, false)]);
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();
        Assert.Contains("Expired 15 Dec", page.Find("#invite-7").TextContent);

        page.Find("#invite-7 button").Click();

        Assert.Equal([7L], Server.Sent<IInviteService, long>(service => service.ResendAsync(0, default)));
        Assert.Equal("Sara", page.Find("#sent-invite bdi").TextContent);
    }

    [Theory]
    [InlineData("en", false, "Link no longer works", "Resend the invite to make a new link.")]
    [InlineData("ar", true, "لم يعد الرابط يعمل", "أعد إرسال الدعوة لإنشاء رابط جديد.")]
    public void An_invite_whose_link_stopped_working_says_so_and_can_be_resent(string code, bool isExpired, string state, string hint)
    {
        UseLanguage(code);
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, isExpired, true)]);
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();
        Assert.Equal(state, page.Find("#invite-7 .text-error").TextContent);
        Assert.EndsWith(hint, page.Find(".section-hint").TextContent);
        AssertFitsAPhone(page);

        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);
        page.Find("#invite-7 button").Click();

        Assert.Equal([7L], Server.Sent<IInviteService, long>(service => service.ResendAsync(0, default)));
        Assert.Empty(page.FindAll("#invite-7 .text-error"));
        Assert.Empty(page.FindAll(".section-hint"));
    }

    [Fact]
    public void A_resend_shows_that_it_is_on_its_way_and_is_sent_once_however_often_it_is_pressed()
    {
        UseLanguage("en");
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default), [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);
        TaskCompletionSource<SentInvite> sending = Server.Hold<IInviteService, SentInvite>(service => service.ResendAsync(0, default));
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-7 button").Click();
        page.Find("#invite-7 button").Click();

        Assert.Equal("true", page.Find("#invite-7 button").GetAttribute("aria-busy"));
        Assert.Equal([7L], Server.Sent<IInviteService, long>(service => service.ResendAsync(0, default)));
        sending.SetResult(new SentInvite(7, "Sara", DefaultServerAnswers.TOKEN, false));
        page.WaitForAssertion(() => Assert.Equal("Sara", page.Find("#sent-invite bdi").TextContent));
        Assert.NotEqual("true", page.Find("#invite-7 button").GetAttribute("aria-busy"));
    }

    [Fact]
    public void A_refused_resend_is_explained_until_one_succeeds()
    {
        UseLanguage("en");
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);
        Server.Refuse<IInviteService>(service => service.ResendAsync(0, default), Refusal.UnknownInvite);
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-7 button").Click();
        Assert.Single(page.FindAll("[role=alert]"));

        Server.Answer<IInviteService, long, SentInvite>(service => service.ResendAsync(0, default),
            inviteId => new SentInvite(inviteId, "Sara", DefaultServerAnswers.TOKEN, false));
        page.Find("#invite-7 button").Click();
        Assert.Empty(page.FindAll("[role=alert]"));
        Assert.Equal("Sara", page.Find("#sent-invite bdi").TextContent);
    }

    [Fact]
    public void A_member_who_is_not_a_workspace_admin_is_told_so_and_sees_no_form()
    {
        UseLanguage("en");
        Server.Refuse<IInviteService>(service => service.ListAsync(default), Refusal.NotWorkspaceAdmin);

        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        Assert.Equal("Only a workspace admin can do this.", page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "Password sign-in is off, so people join by signing in with their organisation account.")]
    [InlineData("ar", "تسجيل الدخول بكلمة المرور متوقف، لذا ينضم الأشخاص بتسجيل الدخول بحساب منظمتهم.")]
    public void With_password_sign_in_off_invites_say_how_people_join_and_only_list_the_waiting(string code, string intro)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, DefaultServerAnswers.ADMIN, false, IsPasswordSignInOn: false, IsProviderConnected: true));
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);

        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        Assert.StartsWith(intro, page.Find(".settings-intro").TextContent);
        Assert.Contains("Sara", page.Find("#invite-7").TextContent);
        Assert.Equal("cancel-invite-7", Assert.Single(page.FindAll("#invite-7 button")).Id);
        Assert.Empty(page.FindAll("#invite-email"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "and then sign in with their organisation account.")]
    [InlineData("ar", "ثم يسجّل الدخول بحساب منظمته.")]
    public void While_teams_come_from_the_providers_groups_invites_say_that_people_sign_in_through_it(string code, string end)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, DefaultServerAnswers.ADMIN, false, IsProviderConnected: true, IsPasswordForAdminsOnly: true));

        Assert.EndsWith(end, Render<InvitesPage>().Find(".settings-intro").TextContent);
    }

    [Fact]
    public void The_message_names_the_person_as_hasana_has_them()
    {
        UseLanguage("en");
        Server.Answer<IInviteService, SentInvite>(service => service.InviteAsync(default!, default), new SentInvite(1, "Omar Stored", DefaultServerAnswers.TOKEN, false));
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-name").Change("Omar Typed");
        page.Find("#invite-email").Change("omar@alnoor.example");
        page.Find("form").Submit();

        Assert.Equal("Omar Stored", page.Find("#sent-invite bdi").TextContent);
    }

    [Theory]
    [InlineData("en", "Cancel invite", "Cancel the invite to \u2068Sara\u2069?", "Keep invite")]
    [InlineData("ar", "إلغاء الدعوة", "إلغاء دعوة \u2068Sara\u2069؟", "إبقاء الدعوة")]
    public void Cancelling_an_invite_asks_first_and_takes_its_link_and_row_away(string code, string cancel, string title, string keep)
    {
        UseLanguage(code);
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default), [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();
        page.Find("#invite-7 button").Click();
        Assert.Single(page.FindAll("#sent-invite"));

        Assert.Equal(cancel, page.Find("#cancel-invite-7").TextContent.Trim());
        page.Find("#cancel-invite-7").Click();

        Assert.Equal(["cancel-invite"], _elements.OpenedDialogs);
        Assert.Equal(title, page.Find("#cancel-invite-title").TextContent);
        Assert.Contains(keep, page.Find("#cancel-invite .dialog-actions").TextContent);
        Assert.Empty(Server.Sent<IInviteService, long>(service => service.CancelAsync(0, default)));

        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default), []);
        page.Find("#cancel-invite-confirm").Click();

        Assert.Equal([7L], Server.Sent<IInviteService, long>(service => service.CancelAsync(0, default)));
        Assert.Empty(page.FindAll("#invite-7"));
        Assert.Empty(page.FindAll("#sent-invite"));
    }

    [Theory]
    [InlineData("en", "This invite is no longer waiting.")]
    [InlineData("ar", "لم تعد هذه الدعوة منتظرة")]
    public void Cancelling_an_invite_that_was_accepted_meanwhile_says_so(string code, string words)
    {
        UseLanguage(code);
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default), [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);
        Server.Refuse<IInviteService>(service => service.CancelAsync(0, default), Refusal.UnknownInvite);
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#cancel-invite-7").Click();
        page.Find("#cancel-invite-confirm").Click();

        Assert.StartsWith(words, page.Find("[role=alert]").TextContent);
    }

    [Theory]
    [InlineData("en", "Reactivate them on the People page")]
    [InlineData("ar", "أعد تفعيله من صفحة الأشخاص")]
    public void Inviting_someone_deactivated_says_to_reactivate_them(string code, string words)
    {
        UseLanguage(code);
        Server.Refuse<IInviteService>(service => service.InviteAsync(default!, default), Refusal.InvitedPersonDeactivated);
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-name").Change("Omar Haddad");
        page.Find("#invite-email").Change("omar@alnoor.example");
        page.Find("form").Submit();

        Assert.Contains(words, page.Find("#invite").TextContent);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Invites_fit_a_phone(string code)
    {
        UseLanguage(code);
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);

        AssertFitsAPhone(Render<InvitesPage>());
    }

    private IReadOnlyList<InviteForm> SentForms() => Server.Sent<IInviteService, InviteForm>(service => service.InviteAsync(default!, default));
}
