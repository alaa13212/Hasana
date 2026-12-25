namespace Hasana.Analyzers.Tests;

/// <summary>Records that services return, and view, row and summary records, built outside their own file.</summary>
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

    private const string ATTRIBUTE = "namespace Hasana.RemoteService; public sealed class RemoteServiceAttribute : System.Attribute;";

    private const string VALUE = "namespace Base; public sealed record Subject(long Id);";

    /// <summary>A layer with a service that finds items: a result as it is listed, one inside another, a value of a layer below, and what it takes.</summary>
    private const string SERVICE = """
        namespace Lower
        {
            public sealed record PaletteItem
            {
                public required long Id { get; init; }

                public string? Place { get; init; }

                public static PaletteItem Of(long id) => new() { Id = id };
            }

            public readonly record struct RuleRunTask(long Id, long? PageProjectId)
            {
                public static RuleRunTask Readable(long id) => new(id, null);
            }

            public abstract record ItemBase(long Id);

            public sealed record KeptItem(long Id) : ItemBase(Id);

            public sealed record RunList(RuleRunTask[] Tasks, KeptItem? Kept);

            public sealed record FindForm(long Id, Place Near);

            public sealed record Place(long Id);

            public sealed record Found(System.Collections.Generic.IReadOnlyList<PaletteItem> Items, Place Near, Base.Subject Subject);

            public sealed record Unserved(long Id);

            public sealed record Policies(long TeamId, bool IsLeadOnly)
            {
                public bool IsFormRequired { get; init; }

                public static Policies From(long id) => new(id, false) { IsFormRequired = true };
            }

            public sealed record State(bool IsSetUp, bool IsProviderConnected = false);

            public abstract record NotedBase(string Name)
            {
                public string? Note { get; init; }
            }

            public sealed record NotedCount(int Count) : NotedBase("Count");

            public readonly record struct Range(int From, int To = 0);

            public sealed record Shortened(int Count, bool IsCut)
            {
                public Shortened(int count) : this(count, false)
                {
                }
            }

            public sealed record Whole(int Count)
            {
                public required string Name { get; init; }

                public bool IsEmpty => Count == 0;
            }

            public readonly record struct Point(int X, int Y);

            public readonly record struct Size
            {
                public required int Width { get; init; }
            }

            public readonly record struct UnservedPoint(int X, int Y);

            public sealed record NamedCount(int Count) : CountBase(Count);

            public abstract record CountBase(int Total);

            public sealed record Filter
            {
                public string? Text { get; init; }
            }

            public sealed record UnservedState(bool IsSetUp = false);

            [Hasana.RemoteService.RemoteService]
            public interface IFinder
            {
                System.Threading.Tasks.Task<Found> FindAsync(FindForm form);

                System.Threading.Tasks.Task<RunList> GetRunsAsync(long id);

                System.Threading.Tasks.Task<Policies> GetPoliciesAsync(Filter filter);

                System.Threading.Tasks.Task<State> GetStateAsync();

                System.Threading.Tasks.Task<NotedCount[]> GetNotesAsync();

                System.Threading.Tasks.Task<Range> GetRangeAsync();

                System.Threading.Tasks.Task<Shortened> GetShortenedAsync();

                System.Threading.Tasks.Task<Whole> GetWholeAsync();

                System.Threading.Tasks.Task<Point> GetPointAsync();

                System.Threading.Tasks.Task<Size> GetSizeAsync();

                System.Threading.Tasks.Task<NamedCount> GetCountAsync();

                System.Threading.Tasks.Task<Filter> GetFilterAsync();
            }

            public interface IInnerFinder
            {
                Unserved Find();

                UnservedState Read();
            }
        }
        """;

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

    [Theory]
    [InlineData("static PaletteItem Read() => new() { Id = 1 };")]
    [InlineData("static PaletteItem Read() => PaletteItem.Of(1) with { Place = \"Garden\" };")]
    [InlineData("static RuleRunTask Read() => new(1, 2);")]
    [InlineData("static RuleRunTask Read() => RuleRunTask.Readable(1) with { PageProjectId = 2 };")]
    [InlineData("static KeptItem Read() => new(1);")]
    public async Task A_record_of_an_item_that_a_service_returns_built_in_another_layer_raises_HSN0023(string member)
    {
        string[] ids = await AnalyzerRun.IdsAboveAsync(("Hasana.RemoteService", ATTRIBUTE), ("Base", VALUE), ("Lower", SERVICE), ("Upper", Reader(member)));

        Assert.Contains(ID, ids);
    }

    [Theory]
    [InlineData("static Policies Read() => new(1, true);")]
    [InlineData("static Policies Read() => new(1, true) { IsFormRequired = true };")]
    [InlineData("static Policies Read() => Policies.From(1) with { IsFormRequired = false };")]
    [InlineData("static State Read() => new(true);")]
    [InlineData("static State Read() => new(true, true);")]
    [InlineData("static NotedCount Read() => new(1);")]
    [InlineData("static Range Read() => new(1);")]
    [InlineData("static Shortened Read() => new(1);")]
    [InlineData("static Point Read() => new();")]
    [InlineData("static Point Read() => new Point { X = 1 };")]
    public async Task A_result_without_an_id_whose_construction_may_leave_out_a_value_raises_HSN0023(string member)
    {
        string[] ids = await AnalyzerRun.IdsAboveAsync(("Hasana.RemoteService", ATTRIBUTE), ("Base", VALUE), ("Lower", SERVICE), ("Upper", Reader(member)));

        Assert.Contains(ID, ids);
    }

    [Theory]
    [InlineData("static Whole Read() => new(1) { Name = \"Open\" };")]
    [InlineData("static Point Read() => new(1, 2);")]
    [InlineData("static Size Read() => new() { Width = 1 };")]
    [InlineData("static UnservedPoint Read() => new();")]
    [InlineData("static NamedCount Read() => new(1);")]
    [InlineData("static Filter Ask() => new();")]
    [InlineData("static UnservedState Read() => new();")]
    [InlineData("static Policies Read() => Policies.From(1);")]
    public async Task A_result_without_an_id_that_must_be_given_whole_input_and_a_record_no_service_returns_raise_nothing(string member)
    {
        string[] ids = await AnalyzerRun.IdsAboveAsync(("Hasana.RemoteService", ATTRIBUTE), ("Base", VALUE), ("Lower", SERVICE), ("Upper", Reader(member)));

        Assert.DoesNotContain(ID, ids);
    }

    [Theory]
    [InlineData("static Base.Subject Read() => new(1);")]
    [InlineData("static FindForm Ask() => new(1, null!);")]
    [InlineData("static Place Near() => new(1);")]
    [InlineData("static Unserved Read() => new(1);")]
    [InlineData("static RunList Read() => new([], null);")]
    public async Task Input_a_value_of_a_lower_layer_a_record_no_service_returns_and_a_whole_one_without_an_id_raise_nothing(string member)
    {
        string[] ids = await AnalyzerRun.IdsAboveAsync(("Hasana.RemoteService", ATTRIBUTE), ("Base", VALUE), ("Lower", SERVICE), ("Upper", Reader(member)));

        Assert.DoesNotContain(ID, ids);
    }

    [Fact]
    public async Task A_record_a_service_returns_built_in_its_own_layer_raises_HSN0023()
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/Remote.cs", ATTRIBUTE), ("Sample/Base.cs", VALUE), ("Sample/Lower.cs", SERVICE), ("Sample/Reader.cs", Reader("static PaletteItem Read() => new() { Id = 1 };")));

        Assert.Contains(ID, ids);
    }

    [Theory]
    [InlineData("static PointView Read() => new(1, 2);", ID)]
    [InlineData("static Lower.PlainView Read() => new(1);", "")]
    public async Task A_struct_view_of_another_layer_raises_HSN0023_only_when_it_is_a_record(string member, string expected)
    {
        const string lower = """
            namespace Lower;

            public readonly record struct PointView(int X, int Y);

            public readonly struct PlainView(int x)
            {
                public int X { get; } = x;

                public static bool operator ==(PlainView left, PlainView right) => left.X == right.X;

                public static bool operator !=(PlainView left, PlainView right) => left.X != right.X;
            }
            """;

        string[] ids = await AnalyzerRun.IdsAboveAsync(("Lower", lower), ("Upper", Reader(member)));

        Assert.Equal(expected, string.Join(",", ids.Where(id => id == ID)));
    }

    private static string Reader(string member) => $"using Lower; namespace Upper; static class Reader {{ {member} }}";
}
