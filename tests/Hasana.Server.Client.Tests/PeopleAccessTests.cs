using Bunit;
using Hasana.Application.PasswordResets;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>What a workspace admin does in People to let someone back in and to name other admins.</summary>
public sealed class PeopleAccessTests : LocalisedContextBase
{
    private const long SARA = 7;
    private const long OMAR = 8;

    private static readonly long ME = DefaultServerAnswers.ADMIN.Id;

    private readonly StubBrowserElements _elements = new();

    private IRenderedComponent<PeoplePage> _page = null!;

    private NavigationManager Navigation => Services.GetRequiredService<NavigationManager>();

    public PeopleAccessTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        Server.Answer<IPasswordResetService, CopiedPasswordResetLink>(service => service.CopyLinkAsync(0, default), new CopiedPasswordResetLink("s3cret"));
    }

    [Theory]
    [InlineData("en", "Copy password reset link", "Password reset link for \u2068Sara\u2069", "It works once, within 60 minutes")]
    [InlineData("ar", "نسخ رابط إعادة تعيين كلمة المرور", "رابط إعادة تعيين كلمة المرور لـ \u2068Sara\u2069", "يعمل مرة واحدة خلال 60 دقيقة")]
    public void A_reset_link_is_made_and_shown_to_pass_on_until_its_dialog_closes(string code, string action, string title, string note)
    {
        Open(code);
        OpenMenu(SARA);
        Assert.Equal(action, _page.Find("#copy-reset-link-7").TextContent.Trim());

        _page.Find("#copy-reset-link-7").Click();

        Assert.Equal([SARA], Server.Sent<IPasswordResetService, long>(service => service.CopyLinkAsync(0, default)));
        Assert.Equal(["person-reset-link"], _elements.OpenedDialogs);
        Assert.Equal(title, _page.Find("#person-reset-link-title").TextContent);
        Assert.EndsWith("/reset-password/s3cret", _page.Find("#reset-link").GetAttribute("value"));
        Assert.Contains(note, _page.Find("#reset-link-note").TextContent);
        AssertFitsAPhone(_page);
        _page.Find("#person-reset-link").TriggerEvent("onclose", EventArgs.Empty);
        Assert.Empty(_page.FindAll("#reset-link"));
    }

    [Fact]
    public void A_refused_reset_link_says_why_and_opens_nothing()
    {
        Server.Refuse<IPasswordResetService>(service => service.CopyLinkAsync(0, default), Refusal.PasswordSignInOff);
        Open("en");
        OpenMenu(SARA);

        _page.Find("#copy-reset-link-7").Click();

        Assert.Equal("Password sign-in is off. Sign in with your organisation account.", _page.Find("[role=alert]").TextContent);
        Assert.Empty(_elements.OpenedDialogs);
    }

    [Fact]
    public void No_reset_link_is_offered_while_password_sign_in_is_off()
    {
        AnswerState(isPasswordSignInOn: false, isGroups: false);
        Open("en");

        OpenMenu(SARA);

        Assert.Empty(_page.FindAll("#copy-reset-link-7"));
    }

    [Theory]
    [InlineData("en", "Remove authenticator code", "Remove the authenticator code of \u2068Sara\u2069?")]
    [InlineData("ar", "إزالة رمز المصادقة", "هل تريد إزالة رمز المصادقة لـ \u2068Sara\u2069؟")]
    public void Removing_a_lost_authenticator_code_asks_first(string code, string action, string title)
    {
        Open(code);
        OpenMenu(SARA);
        Assert.Equal(action, _page.Find("#remove-code-7").TextContent.Trim());

        _page.Find("#remove-code-7").Click();

        Assert.Equal(["remove-person-code"], _elements.OpenedDialogs);
        Assert.Equal(title, _page.Find("#remove-person-code-title").TextContent);
        Assert.Empty(Server.Sent<IPersonService, long>(service => service.RemoveAuthenticatorCodeAsync(0, default)));
        _page.Find("#remove-person-code-confirm").Click();
        Assert.Equal([SARA], Server.Sent<IPersonService, long>(service => service.RemoveAuthenticatorCodeAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "Make workspace admin", "Make \u2068Sara\u2069 a workspace admin?")]
    [InlineData("ar", "تعيين مسؤولًا لمساحة العمل", "هل تريد تعيين \u2068Sara\u2069 مسؤولًا لمساحة العمل؟")]
    public void Making_a_workspace_admin_asks_first(string code, string action, string title)
    {
        Open(code);
        OpenMenu(SARA);
        Assert.Equal(action, _page.Find("#make-admin-7").TextContent.Trim());

        _page.Find("#make-admin-7").Click();

        Assert.Equal(title, _page.Find("#make-workspace-admin-title").TextContent);
        Assert.Empty(Server.Sent<IPersonService, long>(service => service.MakeWorkspaceAdminAsync(0, default)));
        _page.Find("#make-workspace-admin-confirm").Click();
        Assert.Equal([SARA], Server.Sent<IPersonService, long>(service => service.MakeWorkspaceAdminAsync(0, default)));
    }

    [Theory]
    [InlineData("en", "Remove workspace admin", "Remove \u2068Omar\u2069 as workspace admin?")]
    [InlineData("ar", "إزالة دور مسؤول مساحة العمل", "هل تريد إزالة دور مسؤول مساحة العمل من \u2068Omar\u2069؟")]
    public void Taking_the_role_from_another_admin_asks_first(string code, string action, string title)
    {
        Open(code);
        OpenMenu(OMAR);
        Assert.Equal(action, _page.Find("#remove-admin-8").TextContent.Trim());

        _page.Find("#remove-admin-8").Click();

        Assert.Equal(title, _page.Find("#remove-workspace-admin-title").TextContent);
        _page.Find("#remove-workspace-admin-confirm").Click();
        Assert.Equal([OMAR], Server.Sent<IPersonService, long>(service => service.RemoveWorkspaceAdminAsync(0, default)));
        Assert.EndsWith(PeoplePage.ROUTE, "/" + Navigation.ToBaseRelativePath(Navigation.Uri));
    }

    [Theory]
    [InlineData("en", "Stop being a workspace admin?")]
    [InlineData("ar", "هل تريد التخلي عن دور مسؤول مساحة العمل؟")]
    public void An_admin_who_gives_up_the_role_is_asked_and_leaves_the_page_only_admins_open(string code, string title)
    {
        Open(code);
        OpenMenu(ME);
        Assert.Empty(_page.FindAll($"#remove-code-{ME}"));

        _page.Find($"#remove-admin-{ME}").Click();
        Assert.Equal(title, _page.Find("#remove-workspace-admin-title").TextContent);
        _page.Find("#remove-workspace-admin-confirm").Click();

        Assert.Equal([ME], Server.Sent<IPersonService, long>(service => service.RemoveWorkspaceAdminAsync(0, default)));
        _page.WaitForAssertion(() => Assert.Equal(Navigation.BaseUri, Navigation.Uri));
    }

    [Fact]
    public void The_last_active_admin_is_not_offered_to_give_up_the_role()
    {
        Open("en", isOmarDeactivated: true);

        OpenMenu(ME);

        Assert.NotEmpty(_page.FindAll($"#copy-reset-link-{ME}"));
        Assert.Empty(_page.FindAll($"#remove-admin-{ME}"));
    }

    [Fact]
    public void Someone_yet_to_join_is_offered_neither_a_link_nor_the_role()
    {
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default), [new ListedPerson(SARA, "Sara", "sara@alnoor.example", false, false) { IsYetToJoin = true }]);
        UseLanguage("en");
        _page = RenderSignedIn<PeoplePage>(DefaultServerAnswers.ADMIN);

        OpenMenu(SARA);

        Assert.Empty(_page.FindAll("#copy-reset-link-7, #make-admin-7, #remove-code-7"));
    }

    [Theory]
    [InlineData("en", "The sign-in provider's groups decide who is a workspace admin")]
    [InlineData("ar", "مجموعات مزوّد تسجيل الدخول تحدد مسؤولي مساحة العمل")]
    public void While_groups_decide_the_page_says_so_and_offers_no_role_nor_a_link_that_lets_nobody_in(string code, string said)
    {
        AnswerState(isPasswordSignInOn: true, isGroups: true);
        Open(code);

        Assert.StartsWith(said, _page.Find("#admins-from-groups").TextContent);
        OpenMenu(SARA);
        Assert.Empty(_page.FindAll("#make-admin-7, #copy-reset-link-7"));
        OpenMenu(OMAR);
        Assert.Empty(_page.FindAll("#remove-admin-8"));
        Assert.NotEmpty(_page.FindAll("#copy-reset-link-8"));
    }

    private void AnswerState(bool isPasswordSignInOn, bool isGroups) => Server.Answer<ISignInService, SignInState>(service => service.GetStateAsync(default),
        new SignInState(true, DefaultServerAnswers.ADMIN, false, isPasswordSignInOn, IsProviderConnected: true, IsPasswordForAdminsOnly: isGroups));

    private void Open(string code, bool isOmarDeactivated = false)
    {
        UseLanguage(code);
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(ME, "Huda", "huda@alnoor.example", true, false) { HasPasswordAccount = true, HasAuthenticatorCode = true },
            new ListedPerson(SARA, "Sara", "sara@alnoor.example", false, false) { HasPasswordAccount = true, HasAuthenticatorCode = true },
            new ListedPerson(OMAR, "Omar", "omar@alnoor.example", true, isOmarDeactivated) { HasPasswordAccount = true },
        ]);
        Navigation.NavigateTo(PeoplePage.ROUTE);
        _page = RenderSignedIn<PeoplePage>(DefaultServerAnswers.ADMIN);
    }

    private void OpenMenu(long personId) => _page.Find($"#person-actions-{personId}-button").Click();
}
