using Bunit;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Rules;
using Hasana.Server.Client.Browser;
using Hasana.Server.Client.Pages;
using Hasana.Server.Client.Tests.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class PeoplePageTests : LocalisedContextBase
{
    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false, HasLetterShortcuts: true);

    private readonly StubBrowserElements _elements = new();

    public PeoplePageTests()
    {
        Services.AddSingleton<IBrowserElements>(_elements);
        AnswerPeople(isSaraDeactivated: false);
    }

    [Theory]
    [InlineData("en", "People", "Deactivate", "Deactivated")]
    [InlineData("ar", "الأشخاص", "تعطيل", "معطَّل")]
    public void The_page_speaks_its_language(string code, string title, string deactivate, string deactivated)
    {
        UseLanguage(code);

        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(title, page.Find("h1").TextContent);
        page.Find("#person-actions-7-button").Click();
        Assert.Equal(deactivate, page.Find("#deactivate-7").TextContent.Trim());
        Assert.Equal(deactivated, page.Find("#person-8 .badge").TextContent);
    }

    [Theory]
    [InlineData("en", "Only a workspace admin can do this.")]
    [InlineData("ar", "لا يستطيع ذلك إلا مسؤول مساحة العمل.")]
    public void Someone_who_lost_the_role_gets_the_plain_reason_alone_on_opening_the_page_or_on_their_next_change(string code, string reason)
    {
        UseLanguage(code);
        IRenderedComponent<PeoplePage> open = RenderAs(DefaultServerAnswers.ADMIN);
        AskToDeactivateSara(open);
        Server.Refuse<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default), Refusal.NotWorkspaceAdmin);
        Server.Refuse<IPersonService>(service => service.DeactivateAsync(0, default), Refusal.NotWorkspaceAdmin);

        open.Find("#deactivate-person-confirm").Click();
        IRenderedComponent<PeoplePage> opened = RenderAs(DefaultServerAnswers.ADMIN);

        foreach (IRenderedComponent<PeoplePage> page in new[] { open, opened })
        {
            page.WaitForAssertion(() => Assert.Equal(reason, page.Find(".settings-page > p").TextContent));
            Assert.Empty(page.FindAll(".loading, #people, #invite-people, [role=alert]"));
        }
    }

    [Theory]
    [InlineData("en", "Deactivate \u2068سارة\u2069?", "3 open tasks stay assigned", "have to be connected again")]
    [InlineData("ar", "تعطيل \u2068سارة\u2069؟", "تبقى 3 مهام مفتوحة", "ويلزم ربطها من جديد")]
    public void Deactivating_asks_first_and_names_what_happens(string code, string title, string tasks, string back)
    {
        UseLanguage(code);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        AskToDeactivateSara(page);

        Assert.Equal(["deactivate-person"], _elements.OpenedDialogs);
        Assert.Equal(title, page.Find("#deactivate-person-title").TextContent);
        Assert.StartsWith(tasks, page.Find("#deactivate-open-tasks").TextContent);
        Assert.Contains(back, page.Find("#deactivate-person").TextContent);
        Assert.Empty(Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
        AssertFitsAPhone(page);
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void Deactivating_someone_a_rule_uses_names_the_rule_first(string code)
    {
        UseLanguage(code);
        Server.AnswerOneRuleUse();
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        AskToDeactivateSara(page);

        Assert.Null(page.AssertNamesRuleUse(Server, ("deactivate-uses-rules", RuleThing.Person, [7])).TeamId);
        page.Find("#deactivate-person-confirm").Click();
        Assert.Equal([7L], Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
    }

    [Fact]
    public void An_active_person_other_than_the_admin_can_be_deactivated()
    {
        UseLanguage("en");
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.Empty(page.FindAll($"#person-actions-{DefaultServerAnswers.ADMIN.Id}-button"));

        AskToDeactivateSara(page);
        AnswerPeople(isSaraDeactivated: true);
        page.Find("#deactivate-person-confirm").Click();

        Assert.Equal([7L], Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
        page.Find("#person-actions-7-button").Click();
        Assert.Empty(page.FindAll("#deactivate-7"));
        Assert.Equal("Deactivated", page.Find("#person-7 .badge").TextContent);
    }

    [Theory]
    [InlineData("en", "Reactivate")]
    [InlineData("ar", "إعادة التفعيل")]
    public void A_deactivated_person_can_be_reactivated(string code, string reactivate)
    {
        UseLanguage(code);
        AnswerPeople(isSaraDeactivated: true);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#person-actions-7-button").Click();
        Assert.Equal(reactivate, page.Find("#reactivate-7").TextContent.Trim());
        AnswerPeople(isSaraDeactivated: false);
        page.Find("#reactivate-7").Click();

        Assert.Equal([7L], Server.Sent<IPersonService, long>(service => service.ReactivateAsync(0, default)));
        Assert.Empty(page.FindAll("#person-7 .badge"));
    }

    [Theory]
    [InlineData("en", "Not joined", "Deactivated")]
    [InlineData("ar", "لم ينضم بعد", "معطَّل")]
    public void Someone_who_has_not_joined_is_marked_unless_deactivated(string code, string notJoined, string deactivated)
    {
        UseLanguage(code);
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(7, "Sara", "sara@alnoor.example", false, false) { IsYetToJoin = true },
            new ListedPerson(8, "Omar Haddad", "omar@alnoor.example", false, true) { IsYetToJoin = true },
        ]);

        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal([notJoined, deactivated], page.FindAll("#people .badge").Select(badge => badge.TextContent));
    }

    [Fact]
    public void A_refused_deactivation_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IPersonService>(service => service.DeactivateAsync(0, default), Refusal.UnknownPerson);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        AskToDeactivateSara(page);
        page.Find("#deactivate-person-confirm").Click();

        Assert.Equal("Choose a person from the list.", page.Find("[role=alert]").TextContent);
        Assert.Empty(page.FindAll("#person-7 .badge"));
    }

    [Fact]
    public void A_member_who_is_not_a_workspace_admin_is_told_so_and_sees_no_people()
    {
        UseLanguage("en");

        IRenderedComponent<PeoplePage> page = RenderAs(MEMBER);

        Assert.Equal("Only a workspace admin can do this.", page.Find("p").TextContent);
        Assert.Empty(page.FindAll("li"));
    }

    [Theory]
    [InlineData("en", "Show more (150 left)")]
    [InlineData("ar", "عرض المزيد (المتبقي 150)")]
    public void A_long_list_draws_its_first_people_and_says_how_many_are_left(string code, string more)
    {
        UseLanguage(code);
        AnswerPeople(250);

        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(IdsOf(1, 100), RowIdsOf(page));
        Assert.Equal(more, page.Find("#people-more").TextContent.Trim());
        Assert.True(page.Find("#people-more").HasAttribute("data-works-offline"));
        AssertFitsAPhone(page);
    }

    [Fact]
    public void Showing_more_people_moves_focus_to_the_first_new_one_until_everyone_shows()
    {
        UseLanguage("en");
        AnswerPeople(250);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#people-more").Click();

        Assert.Equal(IdsOf(1, 200), RowIdsOf(page));
        Assert.Equal("Show more (50 left)", page.Find("#people-more").TextContent.Trim());
        page.Find("#people-more").Click();
        Assert.Equal(IdsOf(1, 250), RowIdsOf(page));
        Assert.Empty(page.FindAll("#people-more"));
        Assert.Equal([("people", 100), ("people", 200)], _elements.FocusedRows);
    }

    [Fact]
    public void People_already_shown_stay_after_a_change()
    {
        UseLanguage("en");
        AnswerPeople(250);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);
        page.Find("#people-more").Click();

        page.Find("#person-actions-150-button").Click();
        page.Find("#deactivate-150").Click();
        page.Find("#deactivate-person-confirm").Click();

        Assert.Equal(IdsOf(1, 200), RowIdsOf(page));
    }

    [Fact]
    public void A_list_of_a_hundred_people_shows_them_all_and_no_control()
    {
        UseLanguage("en");
        AnswerPeople(100);

        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(IdsOf(1, 100), RowIdsOf(page));
        Assert.Empty(page.FindAll("#people-more"));
    }

    [Theory]
    [InlineData("en", "Admin", "Characters, Rigging", "Invite people", "No person, email or team matches \"\u2068nobody\u2069\".")]
    [InlineData("ar", "مسؤول", "Characters، Rigging", "دعوة الأشخاص", "لا يطابق \"\u2068nobody\u2069\" أي شخص أو بريد أو فريق.")]
    public void People_are_found_by_name_email_or_team_and_lead_to_their_pages(string code, string admin, string teams, string invite, string none)
    {
        UseLanguage(code);
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(6, "Adel Nasser", "gone@alnoor.example", false, true),
            new ListedPerson(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(7, "سارة", "sara@alnoor.example", false, false) { Teams = [new PersonTeam(1, "Characters"), new PersonTeam(2, "Rigging")] },
            .. Enumerable.Range(20, 3).Select(id => new ListedPerson(id, $"Person {id}", $"person{id}@alnoor.example", false, false)),
        ]);

        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        string huda = $"person-{DefaultServerAnswers.ADMIN.Id}";
        Assert.Equal([huda, "person-7", .. IdsOf(20, 22), "person-6"], RowIdsOf(page));
        Assert.Equal(admin, Assert.Single(page.FindAll(".person-admin")).TextContent);
        Assert.Equal(teams, page.Find("#person-7 .person-teams").TextContent.Trim());
        Assert.Equal(PersonLink.PathOf(7), page.Find("#person-7 .row-link").GetAttribute("href"));
        Assert.Equal((InvitesPage.ROUTE, invite), (page.Find("#invite-people").GetAttribute("href"), page.Find("#invite-people").TextContent.Trim()));

        page.Find("#find-person").Input(" rigg");
        Assert.Equal(["person-7"], RowIdsOf(page));
        page.Find("#find-person").Input("HUDA@");
        Assert.Equal([huda], RowIdsOf(page));
        page.Find("#find-person").Input("nobody");
        Assert.Empty(RowIdsOf(page));
        Assert.Contains(none, page.Markup.Replace("&quot;", "\"", StringComparison.Ordinal));
        page.Find("#find-person").Input(string.Empty);
        Assert.Equal(6, RowIdsOf(page).Count());
    }

    [Theory]
    [MemberData(nameof(LANGUAGES))]
    public void People_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(RenderAs(DefaultServerAnswers.ADMIN));
    }

    private static IEnumerable<string> IdsOf(int first, int last) => Enumerable.Range(first, last - first + 1).Select(id => $"person-{id}");

    private static IEnumerable<string?> RowIdsOf(IRenderedComponent<PeoplePage> page) => page.FindAll("#people > li").Select(row => row.Id);

    private static void AskToDeactivateSara(IRenderedComponent<PeoplePage> page)
    {
        page.Find("#person-actions-7-button").Click();
        page.Find("#deactivate-7").Click();
    }

    private void AnswerPeople(int count) =>
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
            Enumerable.Range(1, count).Select(id => new ListedPerson(id, $"Person {id}", $"person{id}@alnoor.example", false, false)).ToList());

    private void AnswerPeople(bool isSaraDeactivated) =>
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(7, "سارة", "sara@alnoor.example", false, isSaraDeactivated) { OpenTaskCount = 3 },
            new ListedPerson(8, "Omar Haddad", "omar@alnoor.example", false, true),
        ]);

    private IRenderedComponent<PeoplePage> RenderAs(SignedInPerson person) =>
        Render<PeoplePage>(parameters => parameters.AddCascadingValue(person));
}
