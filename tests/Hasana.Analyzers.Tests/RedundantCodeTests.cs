namespace Hasana.Analyzers.Tests;

public sealed class RedundantCodeTests
{
    private const string ROW_MARKUP = "Components/Row_razor.g.cs";
    private const string ROW_CODE = "Components/Row_razor.decl.g.cs";
    private const string LOWER = "namespace Lower { public class Tag { } }";

    [Theory]
    [InlineData("HSN0025", "class A { void M(int[] v) { int i = 1; _ = System.Linq.Enumerable.Count(v, i => i > 1); } }")]
    [InlineData("HSN0025", "class A { void M(int[] v) { foreach (int i in v) { System.Func<int, int> f = i => i; f(1); } } }")]
    [InlineData("HSN0025", "class A { void M(object v) { if (v is not int i) return; System.Func<int, int> f = i => i; f(1); } }")]
    [InlineData("HSN0025", "class A(int limit) { int M() => limit; int N() { int limit = 2; return limit; } }")]
    [InlineData("HSN0025", "class A { static int Names() => 1; class B { public int Names { get; set; } } }")]
    [InlineData("HSN0026", "class A { void M(int a, int b = 2) { M(1, 2); } }")]
    [InlineData("HSN0026", "class A { void M(int? a = null, int b = 2) { M(a: null, b: 3); } }")]
    [InlineData("HSN0027", "class A { void M(bool isOn) { if (isOn)\n{\nM(false);\n} } }")]
    [InlineData("HSN0027", "class A { void M(int[] v) { foreach (int i in v)\n{\nM(v);\n} } }")]
    [InlineData("HSN0028", "class A { string M(System.DateOnly day) => day.ToString(\"d\"); }")]
    [InlineData("HSN0028", "class A { System.DateOnly M(string day) => System.DateOnly.Parse(day); }")]
    [InlineData("HSN0029", "class A<T> { static readonly int[] NUMBERS = [1]; }")]
    [InlineData("HSN0031", "class A {\n#region B\n#endregion\n}")]
    public async Task Each_breach_raises_its_diagnostic(string id, string source)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/A.cs", source));

        Assert.Contains(id, ids);
    }

    [Theory]
    [InlineData("HSN0025", "class A { void M(int[] v) { int i = System.Linq.Enumerable.Count(v, i => i > 1); int[] w = v; M(w); } }")]
    [InlineData("HSN0025", "class A { void M(int[] v) { foreach ((int i, int j) in System.Linq.Enumerable.Select(v, (i, j) => (i, j))) M([i, j]); } }")]
    [InlineData("HSN0025", "class A { void M(int[] v) { { int i = 1; M([i]); } _ = System.Linq.Enumerable.Count(v, i => i > 1); } }")]
    [InlineData("HSN0025", "class A(int limit) { int _left = limit; int N() { int limit = 2; return limit + _left; } }")]
    [InlineData("HSN0025", "class A { static int Names() => 1; class B { public int Names(int by) => by; } }")]
    [InlineData("HSN0026", "class A { void M(int a = 1, int b = 2) { M(1, 3); } }")]
    [InlineData("HSN0026", "class A { void M(int a, int b = 2) { M(1, 2); } void M(int a) { } }")]
    [InlineData("HSN0026", "class A { void M(int a = 1, params int[] rest) { M(1, 3); } }")]
    [InlineData("HSN0026", "class A { int M(int a = 1) => a; System.Linq.Expressions.Expression<System.Func<int>> E() => () => M(1); }")]
    [InlineData("HSN0027", "class A { void M(bool isOn) { if (isOn)\n{\nM(false);\n}\nelse\n{\nM(true);\nM(false);\n} } }")]
    [InlineData("HSN0027", "class A { void M(bool isOn) { if (isOn)\n{\nM(\nfalse);\n} } }")]
    [InlineData("HSN0028", "class A { string M(System.DateOnly day) => day.ToString(\"d\", System.Globalization.CultureInfo.InvariantCulture); }")]
    [InlineData("HSN0028", "class A { string M(System.DateOnly day) => day.ToString(\"O\"); }")]
    [InlineData("HSN0029", "class A<T> { static readonly T[] NONE = []; const int COUNT = 1; }")]
    public async Task What_the_rule_allows_raises_nothing(string id, string source)
    {
        string[] ids = await AnalyzerRun.IdsAsync(("Sample/A.cs", source));

        Assert.DoesNotContain(id, ids);
    }

    [Theory]
    [InlineData(true, "object M() => 1;", "")]
    [InlineData(false, "Tag Tag { get; set; } = null!;", "")]
    [InlineData(false, "object M() => new Tag();", "")]
    [InlineData(false, "", "object M() => new Tag();")]
    [InlineData(false, "", "object M() => typeof(global::Lower.Tag);")]
    public async Task A_using_that_neither_the_code_nor_the_markup_of_a_component_needs_raises_HSN0030(bool isReported, string code, string markup)
    {
        string[] ids = await AnalyzerRun.IdsAsync((ROW_CODE, Row(code)), (ROW_MARKUP, Row(markup)), ("Lower/Tag.cs", LOWER));

        Assert.Equal(isReported, ids.Contains("HSN0030"));
    }

    /// <summary>One of the files the Razor compiler makes of a component with one using.</summary>
    private static string Row(string members) =>
        $"namespace Sample\n{{\n#line (1,2)-(1,13) \"Components/Row.razor\"\nusing Lower\n;\n#line hidden\npublic partial class Row {{ {members} }}\n}}";
}
