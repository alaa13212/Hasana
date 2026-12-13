using Bunit;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Server.Client.Pages;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

public sealed class PeoplePageTests : LocalisedContextBase
{
    private static readonly SignedInPerson MEMBER = new(2, "Sara Al-Qahtani", false);

    public PeoplePageTests() =>
        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(7, "سارة", "sara@alnoor.example", false, false),
            new ListedPerson(8, "Omar Haddad", "omar@alnoor.example", false, true),
        ]);

    [Theory]
    [InlineData("en", "People", "Deactivate", "Deactivated")]
    [InlineData("ar", "الأشخاص", "تعطيل", "معطَّل")]
    public void The_page_speaks_its_language(string code, string title, string deactivate, string deactivated)
    {
        UseLanguage(code);

        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Assert.Equal(title, page.Find("h1").TextContent);
        Assert.Equal(deactivate, page.Find("#person-7 button").TextContent);
        Assert.Equal(deactivated, page.Find("#person-8 .badge").TextContent);
    }

    [Fact]
    public void An_active_person_other_than_the_admin_can_be_deactivated()
    {
        UseLanguage("en");
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);
        Assert.Empty(page.FindAll($"#person-{DefaultServerAnswers.ADMIN.Id} button"));
        Assert.Empty(page.FindAll("#person-8 button"));

        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(7, "سارة", "sara@alnoor.example", false, true),
            new ListedPerson(8, "Omar Haddad", "omar@alnoor.example", false, true),
        ]);
        page.Find("#person-7 button").Click();

        Assert.Equal([7L], Server.Sent<IPersonService, long>(service => service.DeactivateAsync(0, default)));
        Assert.Empty(page.FindAll("#person-7 button"));
        Assert.Equal("Deactivated", page.Find("#person-7 .badge").TextContent);
    }

    [Fact]
    public void A_refused_deactivation_says_why()
    {
        UseLanguage("en");
        Server.Refuse<IPersonService>(service => service.DeactivateAsync(0, default), Refusal.UnknownPerson);
        IRenderedComponent<PeoplePage> page = RenderAs(DefaultServerAnswers.ADMIN);

        Server.Answer<IPersonService, IReadOnlyList<ListedPerson>>(service => service.ListAsync(default),
        [
            new ListedPerson(DefaultServerAnswers.ADMIN.Id, DefaultServerAnswers.ADMIN.Name, "huda@alnoor.example", true, false),
            new ListedPerson(7, "سارة", "sara@alnoor.example", false, true),
            new ListedPerson(8, "Omar Haddad", "omar@alnoor.example", false, true),
        ]);
        page.Find("#person-7 button").Click();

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
    [MemberData(nameof(LANGUAGES))]
    public void People_fit_a_phone(string code)
    {
        UseLanguage(code);

        AssertFitsAPhone(RenderAs(DefaultServerAnswers.ADMIN));
    }

    private IRenderedComponent<PeoplePage> RenderAs(SignedInPerson person) =>
        Render<PeoplePage>(parameters => parameters.AddCascadingValue(person));
}
