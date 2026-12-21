namespace Hasana.Analyzers.Tests;

/// <summary>View, row and summary records built outside their own file.</summary>
public sealed class ResultRecordFactoryTests
{
    private const string VIEW = """
        namespace Sample;

        public sealed record TagView(long Id, string Name)
        {
            public static TagView From(Tag tag) => new(tag.Id, tag.Name);
        }

        public sealed record Tag(long Id, string Name);
        """;

    private const string ID = "HSN0023";

    [Theory]
    [InlineData("namespace Sample; static class TagService { static TagView Read(Tag tag) => new TagView(tag.Id, tag.Name); }")]
    [InlineData("namespace Sample; static class TagService { static TagView Read(Tag tag) => new(tag.Id, tag.Name); }")]
    [InlineData("namespace Sample; static class TagService { static TagView[] Read(Tag tag) => [new(tag.Id, tag.Name)]; }")]
    [InlineData("namespace Sample; static class TagService { static TagView Rename(TagView view) => view with { Name = \"New\" }; }")]
    public async Task A_view_built_outside_its_file_raises_HSN0023(string service)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/TagView.cs", VIEW), ("Sample/TagService.cs", service));

        Assert.Contains(ID, ids);
    }

    [Theory]
    [InlineData("namespace Sample; static class TagService { static TagView Read(Tag tag) => TagView.From(tag); }")]
    [InlineData("namespace Sample; sealed record Tally(int Count); static class TagService { static Tally Count() => new(1); }")]
    [InlineData("namespace Sample; sealed class BoardView; static class TagService { static BoardView Show() => new(); }")]
    public async Task A_view_built_through_its_factory_raises_nothing(string service)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/TagView.cs", VIEW), ("Sample/TagService.cs", service));

        Assert.DoesNotContain(ID, ids);
    }

    [Theory]
    [InlineData("namespace Sample; public readonly record struct PointView(int X, int Y);", "static PointView Read() => new(1, 2);")]
    [InlineData("namespace Sample; public sealed record BoxView<T>(T Item);", "static BoxView<int> Read() => new(1);")]
    [InlineData("namespace Sample; public static class Board { public sealed record CardView(int Id); }", "static Board.CardView Read() => new(1);")]
    [InlineData("namespace Sample; public readonly record struct PointView(int X, int Y);", "static PointView Move(PointView point) => point with { X = 3 };")]
    public async Task Every_kind_of_view_built_outside_its_file_raises_HSN0023(string view, string member)
    {
        string service = $"namespace Sample; static class Reader {{ {member} }}";

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Views.cs", view), ("Sample/Reader.cs", service));

        Assert.Contains(ID, ids);
    }

    [Theory]
    [InlineData("public sealed record TaskRow(long Id, string Section) { public static TaskRow From(long id) => new(id, \"\"); }", "static TaskRow Read() => new(1, \"Done\");")]
    [InlineData("public sealed record TaskRow(long Id, string Section) { public static TaskRow From(long id) => new(id, \"\"); }", "static TaskRow Place(long id) => TaskRow.From(id) with { Section = \"Done\" };")]
    [InlineData("public sealed record WorkloadSummary(int Open);", "static WorkloadSummary Read() => new(3);")]
    [InlineData("public readonly record struct WorkloadSummary(int Open);", "static WorkloadSummary Add(WorkloadSummary summary) => summary with { Open = 4 };")]
    public async Task A_row_or_summary_built_outside_its_file_raises_HSN0023(string record, string member)
    {
        string service = $"namespace Sample; static class Reader {{ {member} }}";

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Records.cs", $"namespace Sample; {record}"), ("Sample/Reader.cs", service));

        Assert.Contains(ID, ids);
    }

    [Theory]
    [InlineData("public sealed record TaskRow(long Id, string Section) { public static TaskRow From(long id) => new(id, \"\"); }", "static TaskRow Read() => TaskRow.From(1);")]
    [InlineData("public sealed class TaskRow { }", "static TaskRow Read() => new();")]
    [InlineData("public sealed record Rowing(int Count);", "static Rowing Read() => new(1);")]
    public async Task A_row_built_through_its_factory_or_a_class_named_like_one_raises_nothing(string record, string member)
    {
        string service = $"namespace Sample; static class Reader {{ {member} }}";

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Records.cs", $"namespace Sample; {record}"), ("Sample/Reader.cs", service));

        Assert.DoesNotContain(ID, ids);
    }

    [Theory]
    [InlineData("public readonly record struct PointView(int X, int Y) { public static PointView Origin() => new(0, 0); }")]
    [InlineData("public sealed record BoxView<T>(T Item) { public static BoxView<T> Of(T item) => new(item); }")]
    [InlineData("public static class Board { public sealed record CardView(int Id); public static CardView First() => new(1); }")]
    [InlineData("public sealed record TallyView(int Count) { public TallyView Next() => this with { Count = Count + 1 }; }")]
    [InlineData("public sealed record TallyView(int Count); static class Tallies { static TallyView Next(TallyView view) => view with { Count = 2 }; }")]
    public async Task Every_kind_of_view_built_in_its_own_file_raises_nothing(string source)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Views.cs", $"namespace Sample; {source}"));

        Assert.DoesNotContain(ID, ids);
    }

    [Fact]
    public async Task A_Razor_code_behind_building_a_view_raises_HSN0023()
    {
        const string codeBehind = "namespace Sample; partial class TagsPage { static TagView Show() => new(1, \"Urgent\"); }";

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/TagView.cs", VIEW), ("Pages/TagsPage.razor.cs", codeBehind));

        Assert.Contains(ID, ids);
    }

    [Fact]
    public async Task A_test_project_may_build_a_view_itself()
    {
        const string test = "namespace Sample; static class TagViewTests { static TagView Make() => new(1, \"Urgent\"); }";

        string[] ids = await AnalyzerRun.IdsInAsync("Sample.Tests", ("Sample/TagView.cs", VIEW), ("Sample/TagViewTests.cs", test));

        Assert.DoesNotContain(ID, ids);
    }

    [Theory]
    [InlineData("Pages/Tags.razor", ID)]
    [InlineData("Remote/TagProxy.cs", "")]
    public async Task Generated_code_raises_HSN0023_only_for_a_Razor_component(string source, string expected)
    {
        string generated = $$"""
            // <auto-generated/>
            namespace Sample;

            static class TagsPage
            {
            #line 4 "{{source}}"
                static TagView Show() => new(1, "Urgent");
            #line default
            }
            """;

        string[] ids = await AnalyzerRun.IdsAsync(("Sample/TagView.cs", VIEW), ("Sample/TagsPage.g.cs", generated));

        Assert.Equal(expected, string.Join(",", ids.Where(id => id == ID)));
    }
}
