using Hasana.Infrastructure.Highlighting;

namespace Hasana.Infrastructure.Tests;

public sealed class CodeHighlighterTests
{
    [Fact]
    public void A_line_whose_first_read_runs_out_of_time_still_has_all_its_colours()
    {
        CodeHighlighter highlighter = new() { LineLimit = TimeSpan.FromTicks(1) };

        IReadOnlyList<IReadOnlyList<CodeSpan>>? lines = highlighter.Read(["int a = 1; // <b>", "int b = 2;"], "c#", TestContext.Current.CancellationToken);

        Assert.Equal([3, 2], lines!.Select(spans => spans.Count));
    }
}
