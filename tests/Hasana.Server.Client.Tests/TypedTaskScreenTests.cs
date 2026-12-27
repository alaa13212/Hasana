using Bunit;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Pages;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Hasana.Server.Client.Tests;

/// <summary>Adding a task with a person and a day typed in its line.</summary>
public sealed class TypedTaskScreenTests : ProjectPageContextBase
{
    private const string BOX = "#quick-add-31";
    private const string FORM = "#quick-add-form-31";
    private const string LINE = "Rig the horse @huda tomorrow";

    private static readonly PersonSummary HUDA = new(7, "Huda Karim", string.Empty);
    private static readonly DateOnly TOMORROW = DateOnly.FromDateTime(DefaultServerAnswers.POSTED.ToOffset(TimeSpan.FromHours(3)).Date).AddDays(1);

    public TypedTaskScreenTests() =>
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default), new NewTaskReach([HUDA, MONA], true));

    [Theory]
    [InlineData("en", "list", "Tomorrow")]
    [InlineData("ar", "list", "غدًا")]
    [InlineData("en", "board", "Tomorrow")]
    [InlineData("ar", "board", "غدًا")]
    public void What_the_line_says_shows_as_it_is_typed_and_in_the_row_before_the_server_answers(string code, string view, string day)
    {
        UseLanguage(code);
        TaskCompletionSource<long> adding = Server.Hold<ITaskService, long>(service => service.QuickAddAsync(default!, default));
        IRenderedComponent<ProjectPage> page = ShowTyping(view, LINE);

        page.WaitForAssertion(() => Assert.Contains("Huda Karim", page.Find($"{BOX}-parts").TextContent, StringComparison.Ordinal));
        Assert.Contains(day, page.Find($"{BOX}-parts").TextContent, StringComparison.Ordinal);
        AssertFitsAPhone(page);
        AddTyped(page, LINE);

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(("Rig the horse", HUDA.Id, TOMORROW), (sent.Name, sent.AssigneeId, sent.DueDate));
        string added = page.Find(".is-being-added").OuterHtml;
        Assert.Contains("Rig the horse", added, StringComparison.Ordinal);
        Assert.Contains("Huda Karim", added, StringComparison.Ordinal);
        Assert.Contains(day, added, StringComparison.Ordinal);
        Assert.Empty(page.FindAll($"{BOX}-parts"));

        adding.SetException(new RefusedException(Refusal.DueDateNotAllowed));

        page.WaitForAssertion(() => Assert.Equal(LINE, page.Find(BOX).GetAttribute("value")));
        Assert.Empty(page.FindAll(".is-being-added"));
    }

    [Fact]
    public void Words_taken_off_the_line_go_back_into_the_name()
    {
        IRenderedComponent<ProjectPage> page = ShowTyping("list", LINE);
        page.WaitForElement($"{BOX}-parts-keep-day");
        page.Find(BOX).Change(LINE);

        page.Find($"{BOX}-parts-keep-day").Click();
        page.Find(FORM).Submit();

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(("Rig the horse tomorrow", HUDA.Id, null), (sent.Name, sent.AssigneeId, sent.DueDate));
    }

    [Fact]
    public void Another_person_the_words_name_can_be_picked()
    {
        const string ambiguous = "Rig the horse @a";
        PeopleNamed("Adam Noor", "Aziz Noor");
        IRenderedComponent<ProjectPage> page = ShowTyping("list", ambiguous);
        page.WaitForElement($"{BOX}-parts-person-12");
        page.Find(BOX).Change(ambiguous);

        page.Find($"{BOX}-parts-person-12").Click();
        page.Find(FORM).Submit();

        QuickAddForm sent = Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default)));
        Assert.Equal(("Rig the horse", 12L), (sent.Name, sent.AssigneeId));
    }

    [Fact]
    public void A_line_is_added_as_typed_when_it_is_not_known_whom_a_task_may_go_to()
    {
        Server.Refuse<ITaskService>(service => service.GetNewTaskReachAsync(0, default), Refusal.UnknownProject);
        IRenderedComponent<ProjectPage> page = ShowTyping("list", LINE);

        AddTyped(page, LINE);

        page.WaitForAssertion(() => Assert.Equal(LINE, Assert.Single(Server.Sent<ITaskService, QuickAddForm>(service => service.QuickAddAsync(default!, default))).Name));
    }

    private void PeopleNamed(params string[] names) =>
        Server.Answer<ITaskService, NewTaskReach>(service => service.GetNewTaskReachAsync(0, default),
            new NewTaskReach(names.Select((name, index) => new PersonSummary(11 + index, name, string.Empty)).ToList(), true));

    private IRenderedComponent<ProjectPage> ShowTyping(string view, string line)
    {
        Services.GetRequiredService<NavigationManager>().NavigateTo($"{ProjectLink.PathOf(DefaultServerAnswers.LAUNCH)}?view={view}");
        IRenderedComponent<ProjectPage> page = Show();
        page.Find(BOX).Focus();
        page.Find(BOX).Input(line);
        return page;
    }

    private static void AddTyped(IRenderedComponent<ProjectPage> page, string line)
    {
        page.Find(BOX).Change(line);
        page.Find(FORM).Submit();
    }
}
