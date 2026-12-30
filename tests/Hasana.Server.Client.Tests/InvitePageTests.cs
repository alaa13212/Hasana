using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Invites;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class InvitePageTests : LocalisedContextBase
{

    [Theory]
    [InlineData("en", "Join your workspace", "At least 14 characters.", "Set password and sign in")]
    [InlineData("ar", "انضم إلى مساحة عملك", "14 حرفًا على الأقل.", "تعيين كلمة المرور وتسجيل الدخول")]
    public void The_invite_page_speaks_its_language_and_names_who_is_invited(string code, string title, string hint, string submit)
    {
        UseLanguage(code);

        IRenderedComponent<InvitePage> page = Open();

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(DefaultServerAnswers.INVITE_DETAILS.OrganisationName, page.Find("#invite-organisation bdi").TextContent);
        Assert.Equal(DefaultServerAnswers.INVITE_DETAILS.Name, page.Find("#invite-name bdi").TextContent);
        Assert.Equal(DefaultServerAnswers.INVITE_DETAILS.Email, page.Find("#invite-email bdi").TextContent);
        Assert.Equal(hint, page.Find("#password-hint").TextContent);
        Assert.Equal(submit, page.Find("button[type=submit]").TextContent);
    }

    [Fact]
    public void Accepting_sends_the_link_password_and_language_and_goes_home()
    {
        UseLanguage("ar");
        IRenderedComponent<InvitePage> page = Open();

        page.Find("#password").Change("a long and memorable passphrase");
        page.Find("form").Submit();

        AcceptInviteForm sent = Assert.Single(Server.Sent<IInviteService, AcceptInviteForm>(service => service.AcceptAsync(default!, default)));
        Assert.Equal(DefaultServerAnswers.TOKEN, sent.Token);
        Assert.Equal("a long and memorable passphrase", sent.Password);
        Assert.Same(Language.ARABIC, sent.Language);
        Assert.Equal(Home.ROUTE, Assert.Single(Services.GetRequiredService<BunitNavigationManager>().History).Uri);
    }

    [Fact]
    public void A_short_password_is_refused_before_anything_is_sent()
    {
        UseLanguage("en");
        IRenderedComponent<InvitePage> page = Open();

        page.Find("#password").Change("13 characters");
        page.Find("form").Submit();

        Assert.Empty(Server.CallsTo<IInviteService>(service => service.AcceptAsync(default!, default)));
        Assert.Equal("Use at least 14 characters.", page.Find("#password-refusal").TextContent);
    }

    [Theory]
    [InlineData(Refusal.InviteExpired, "This invite expired. Ask a workspace admin to send it again.")]
    [InlineData(Refusal.InvalidInviteLink, "This invite link no longer works. Ask a workspace admin to send it again.")]
    public void An_unusable_link_says_why_and_shows_no_form(Refusal refusal, string expected)
    {
        UseLanguage("en");
        Server.Refuse<IInviteService>(service => service.OpenAsync(default!, default), refusal);
        Server.Refuse<IInviteService>(service => service.AcceptAsync(default!, default), refusal);

        IRenderedComponent<InvitePage> page = Open();

        Assert.Equal(expected, page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("form"));
    }

    [Theory]
    [InlineData("en", false, "If you already joined, sign in")]
    [InlineData("ar", false, "إذا كنت قد انضممت من قبل، فسجّل الدخول")]
    [InlineData("en", true, "If you already joined, go to Home")]
    [InlineData("ar", true, "إذا كنت قد انضممت من قبل، فانتقل إلى الرئيسية")]
    public void An_unusable_link_leads_those_who_joined_on(string code, bool isSignedIn, string words)
    {
        UseLanguage(code);
        AnswerSignedIn(isSignedIn ? DefaultServerAnswers.ADMIN : null);
        Server.Refuse<IInviteService>(service => service.OpenAsync(default!, default), Refusal.InvalidInviteLink);

        IRenderedComponent<InvitePage> page = Open();

        Assert.Equal((words, isSignedIn ? Home.ROUTE : SignInPage.ROUTE), (page.Find("#already-joined").TextContent, page.Find("#already-joined").GetAttribute("href")));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Joining with this invite signs")]
    [InlineData("ar", "الانضمام بهذه الدعوة يسجّل خروج")]
    public void Somebody_elses_invite_says_who_is_signed_in_and_that_joining_signs_them_out(string code, string words)
    {
        UseLanguage(code);
        AnswerSignedIn(DefaultServerAnswers.ADMIN);

        IRenderedComponent<InvitePage> page = Open();

        Assert.Contains(words, page.Find("#signed-in-as").TextContent);
        Assert.Equal(DefaultServerAnswers.ADMIN.Name, page.Find("#signed-in-as bdi").TextContent);
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Nobody_is_warned_when_nobody_else_is_signed_in(bool isForCaller)
    {
        UseLanguage("en");
        AnswerSignedIn(isForCaller ? DefaultServerAnswers.ADMIN : null);
        Server.Answer<IInviteService, InviteDetails>(service => service.OpenAsync(default!, default), DefaultServerAnswers.INVITE_DETAILS with { IsForCaller = isForCaller });

        Assert.Empty(Open().FindAll("#signed-in-as"));
    }

    [Fact]
    public void Nobody_is_warned_when_only_admins_sign_in_with_a_password()
    {
        UseLanguage("en");
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, DefaultServerAnswers.ADMIN, true, IsProviderConnected: true, IsPasswordForAdminsOnly: true));

        IRenderedComponent<InvitePage> page = Open();

        Assert.Empty(page.FindAll("#signed-in-as"));
        Assert.Single(page.FindAll("form"));
    }

    [Theory]
    [InlineData("en", "Password sign-in is off. Sign in with your organisation account.")]
    [InlineData("ar", "تسجيل الدخول بكلمة المرور متوقف. سجّل الدخول بحساب منظمتك.")]
    public void With_password_sign_in_off_an_invite_offers_the_provider_instead_of_a_password(string code, string notice)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
            new SignInState(true, null, true, IsPasswordSignInOn: false, IsProviderConnected: true));
        Server.Refuse<IInviteService>(service => service.OpenAsync(default!, default), Refusal.InviteExpired);

        IRenderedComponent<InvitePage> page = Open();

        Assert.Equal(notice, page.Find("#password-sign-in-off").TextContent);
        Assert.Single(page.FindAll("#provider-sign-in"));
        Assert.Empty(page.FindAll("form"));
        Assert.Empty(page.FindAll("[role=alert]"));
        AssertFitsAPhone(page);
    }

    [Theory]
    [InlineData("en", "Save password", "Your password is saved. Sign in with your organisation account to go on.")]
    [InlineData("ar", "حفظ كلمة المرور", "حُفظت كلمة مرورك. سجّل الدخول بحساب منظمتك للمتابعة.")]
    public void An_accepted_invite_that_starts_no_session_sends_the_person_to_the_provider(string code, string submit, string notice)
    {
        UseLanguage(code);
        Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, null, true, IsProviderConnected: true, IsPasswordForAdminsOnly: true));
        Server.Answer<IInviteService, SavedPassword>(service => service.AcceptAsync(default!, default), SavedPassword.ForProvider);
        IRenderedComponent<InvitePage> page = Open();

        Assert.Equal(submit, page.Find("button[type=submit]").TextContent);
        AssertSendsToProviderOnceSaved(page, notice);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void The_invite_page_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Open());
    }

    private void AnswerSignedIn(SignedInPerson? person) => Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default), new SignInState(true, person, false));

    private IRenderedComponent<InvitePage> Open() =>
        Render<InvitePage>(parameters => parameters.Add(page => page.Token, DefaultServerAnswers.TOKEN));
}
