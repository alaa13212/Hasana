using Bunit;
using Hasana.Application.Invites;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Server.Client.Tests;

public sealed class InvitesPageTests : LocalisedContextBase
{
    private static readonly DateTimeOffset EXPIRES = new(2026, 12, 15, 9, 0, 0, TimeSpan.Zero);

    public InvitesPageTests()
    {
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
        Server.Answer<IInviteService, SentInvite>(service => service.InviteAsync(default!, default), new SentInvite(1, DefaultServerAnswers.TOKEN, true));
        IRenderedComponent<InvitesPage> page = Render<InvitesPage>();

        page.Find("#invite-name").Change("Omar Haddad");
        page.Find("#invite-email").Change("omar@alnoor.example");
        page.Find("form").Submit();

        Assert.Contains("The invite was emailed.", page.Find("#sent-invite").TextContent);
        page.Find("#invite-link-copy").Click();
        Assert.Equal("Copied", page.Find("#invite-link-copy").TextContent.Trim());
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
            inviteId => new SentInvite(inviteId, DefaultServerAnswers.TOKEN, false));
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
        Assert.Empty(page.FindAll("#invite-7 button"));
        Assert.Empty(page.FindAll("form"));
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

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Invites_fit_a_phone(string code)
    {
        UseLanguage(code);
        Server.Answer<IInviteService, IReadOnlyList<WaitingInvite>>(service => service.ListAsync(default),
            [new WaitingInvite(7, "Sara", "sara@alnoor.example", EXPIRES, false, false)]);

        AssertFitsAPhone(Render<InvitesPage>());
    }
}
