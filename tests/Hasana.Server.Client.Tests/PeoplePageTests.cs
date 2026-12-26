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

    public PeoplePageTests() => AnswerPeople(isSaraDeactivated: false);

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
    [MemberData(nameof(LANGUAGES))]
    public void Deactivating_someone_a_rule_uses_names_the_rule_first(string code)
    {
        UseLanguage(code);
        Services.AddSingleton<IBrowserElements>(new StubBrowserElements());
        Server.AnswerOneRuleUse();
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#person-actions-7-button").Click();
        page.Find("#deactivate-7").Click();

        Assert.Null(page.AssertNamesRuleUse(Server, ("person-rules-rules", RuleThing.Person, [7])).TeamId);
        Assert.Empty(Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
        page.Find("#person-rules-confirm").Click();
        Assert.Equal([7L], Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
    }

    [Fact]
    public void An_active_person_other_than_the_admin_can_be_deactivated()
    {
        UseLanguage("en");
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.Empty(page.FindAll($"#person-actions-{DefaultServerAnswers.ADMIN.Id}-button"));
        Assert.Empty(page.FindAll("#person-actions-8-button"));

        AnswerPeople(isSaraDeactivated: true);
        page.Find("#person-actions-7-button").Click();
        page.Find("#deactivate-7").Click();

        Assert.Equal([7L], Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
        Assert.Empty(page.FindAll("#person-actions-7-button"));
        Assert.Equal("Deactivated", page.Find("#person-7 .badge").TextContent);
    }

    [Fact]
    public void A_refused_deactivation_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IPersonService>(service => service.DeactivateAsync(0, default), Refusal.UnknownPerson);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        AnswerPeople(isSaraDeactivated: true);
        page.Find("#person-actions-7-button").Click();
        page.Find("#deactivate-7").Click();

        Assert.Equal("Choose a person from the list.", page.Find("[role=alert]").TextContent);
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
        StubBrowserElements elements = new();
        Services.AddSingleton<IBrowserElements>(elements);
        AnswerPeople(250);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        page.Find("#people-more").Click();

        Assert.Equal(IdsOf(1, 200), RowIdsOf(page));
        Assert.Equal("Show more (50 left)", page.Find("#people-more").TextContent.Trim());
        page.Find("#people-more").Click();
        Assert.Equal(IdsOf(1, 250), RowIdsOf(page));
        Assert.Empty(page.FindAll("#people-more"));
        Assert.Equal([("people", 100), ("people", 200)], elements.FocusedRows);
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
    [MemberData(nameof(LANGUAGES))]
    public void People_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(RenderAs(DefaultServerAnswers.ADMIN));
    }

    private static IEnumerable<string> IdsOf(int first, int last) => Enumerable.Range(first, last - first + 1).Select(id => $"person-{id}");

    private static IEnumerable<string?> RowIdsOf(IRenderedComponent<PeoplePage> page) => page.FindAll("#people > li").Select(row => row.Id);

    private void AnswerPeople(int count) =>
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
            Enumerable.Range(1, count).Select(id => new ListedPerson(id, $"Person {id}", $"person{id}@alnoor.example", false, false)).ToList());

    private void AnswerPeople(bool isSaraDeactivated) =>
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(7, "سارة", "sara@alnoor.example", false, isSaraDeactivated),
            new ListedPerson(8, "Omar Haddad", "omar@alnoor.example", false, true),
        ]);

    private IRenderedComponent<PeoplePage> RenderAs(SignedInPerson person) =>
        Render<PeoplePage>(parameters => parameters.AddCascadingValue(person));
}
