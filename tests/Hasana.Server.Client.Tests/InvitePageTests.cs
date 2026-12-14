using Bunit;
using Bunit.TestDoubles;
using Hasana.Application.Invites;
using Hasana.Application.Refusals;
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
    [InlineData(Refusal.InvalidInviteLink, "This invite link does not work. It was used, or replaced by a newer one. Ask a workspace admin to send it again.")]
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
    [MemberData(nameof(LANGUAGES))]
    public void The_invite_page_fits_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(Open());
    }

    private IRenderedComponent<InvitePage> Open() =>
        Render<InvitePage>(parameters => parameters.Add(page => page.Token, DefaultServerAnswers.TOKEN));
}
