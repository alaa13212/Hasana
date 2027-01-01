using Hasana.Application.Palette;
using Hasana.Domain.Comments;
using Hasana.Domain.Search;
using Hasana.Server.Client.Palette;

namespace Hasana.Server.Client.Tests;

public sealed class PaletteMatchTests
{
    private const long OPENED = 4;

    [Fact]
    public void A_name_that_goes_on_after_twenty_words_is_no_whole_match_of_them()
    {
        string typed = string.Join(' ', Enumerable.Range(1, 20).Select(number => $"word{number}"));

        Assert.Equal([typed, $"{typed} and more"], Found(typed, Named($"{typed} and more"), Named(typed)));
    }

    [Theory]
    [InlineData("re", "Checkout rewrite")]
    [InlineData("reports", "Reports")]
    public void A_project_opened_lately_comes_before_a_page_one_step_better_and_not_before_the_page_named(string typed, string best) =>
        Assert.Equal(best, Found(typed, Page("Reports"), Project(OPENED, "Checkout rewrite"), Project(5, "Weekly reports"))[0]);

    [Fact]
    public void A_match_two_steps_better_stays_before_what_was_opened_lately() =>
        Assert.Equal(["Reports", "Weekly reports"], Found("reports", Project(OPENED, "Weekly reports"), Page("Reports")));

    [Fact]
    public void The_task_whose_number_was_typed_comes_before_a_whole_name_opened_lately() =>
        Assert.Equal(["Design", "118"], Found("118", Project(OPENED, "118"), Of(new PaletteItem { Kind = PaletteKind.Task, Id = 118, Name = "Design", Match = NameMatch.Number })));

    [Theory]
    [InlineData("كت", "إعادة كتابة الدفع", "كتب")]
    [InlineData("كِت", "إعادة كِتابة الدفع", "كُتب")]
    [InlineData("كت", "إعادة كِتابة الدفع", "كُتُب")]
    [InlineData("كِت", "إعادة كتابة الدفع", "كتب")]
    public void Marks_do_not_change_the_order_of_Arabic_names(string typed, string project, string page)
    {
        Assert.Equal([project, page], Found(typed, Page(page), Project(OPENED, project)));
        Assert.Equal([page, project], Found(typed, Project(5, project), Page(page)));
    }

    [Fact]
    public void Among_equals_open_comes_before_closed_then_pinned_then_items_then_pages_then_actions_then_the_name()
    {
        PaletteItem project = new() { Kind = PaletteKind.Project, Id = 1, Name = "Plan z" };

        Assert.Equal(["Plan pinned", "Plan a", "Plan z", "Plan page", "Plan action"], Found("plan",
            Named("Plan action"), Page("Plan page"), Of(project), Of(project with { Id = 3, Name = "Plan a" }),
            Of(project with { Id = 6, Name = "Plan pinned", IsPinned = true })));
        Assert.Equal(["Plan action", "Plan closed"], Found("plan", Of(project with { Name = "Plan closed", IsClosed = true, IsPinned = true }), Named("Plan action")));
    }

    [Fact]
    public void Groups_stand_in_the_order_of_their_best_entry_and_the_best_of_all_stands_alone_on_top()
    {
        PaletteGroup pages = new("PalettePages", [Page("Team plan"), Page("Plan")]);
        PaletteGroup projects = new("Projects", [Project(1, "A plan"), Project(2, "Plan b")]);
        PaletteGroup none = new("Teams", [Named("Art")]);

        IReadOnlyList<PaletteGroup> found = PaletteMatch.WithBestOnTop(PaletteMatch.Matching([projects, none, pages], new PaletteQuery("plan", [])));

        Assert.Equal([("PaletteBest", "Plan"), ("PalettePages", "Team plan"), ("Projects", "Plan b, A plan")], found.Select(group => (group.HeadingKey, string.Join(", ", group.Entries.Select(entry => entry.Key)))));
    }

    /// <summary>The names found for <paramref name="typed" /> among <paramref name="entries" />, the project <see cref="OPENED" /> being opened lately, the best first.</summary>
    private static IReadOnlyList<string> Found(string typed, params PaletteEntry[] entries) =>
        PaletteMatch.Matching([new PaletteGroup("Projects", entries)], new PaletteQuery(typed, [new MentionLink(MentionKind.Project, OPENED)])).SelectMany(group => group.Entries).Select(entry => entry.Key).ToList();

    private static PaletteEntry Project(long id, string name) => Of(new PaletteItem { Kind = PaletteKind.Project, Id = id, Name = name });

    private static PaletteEntry Of(PaletteItem item) => Named(item.Name) with { Item = item };

    private static PaletteEntry Page(string name) => Named(name) with { IsPage = true };

    private static PaletteEntry Named(string name) => new() { Key = name, Label = _ => { }, Names = [name] };
}
