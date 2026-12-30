using System.Diagnostics;
using Hasana.Application.Extensions;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Search;
using Markdig.Extensions.Tables;
using Markdig.Syntax;

namespace Hasana.Infrastructure.Tests;

public sealed class HostileMarkdownTests
{
    private const int FILE_LENGTH = 1024 * 1024;
    private const int PART_LENGTH = 64 * 1024 - 2;

    /// <summary>The most cells the tables of a hostile text here may have.</summary>
    private const int MAX_CELLS = 6_000;

    private static readonly TimeSpan LIMIT = TimeSpan.FromMilliseconds(200);

    /// <summary>How long after its limit work may still take, on a busy machine.</summary>
    private static readonly TimeSpan GRACE = TimeSpan.FromSeconds(4);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory(DisableParallelization = true)]
    [InlineData("[a](")]
    [InlineData("[")]
    [InlineData("![[]")]
    [InlineData("*a_")]
    [InlineData("**a ")]
    [InlineData("a*~~")]
    [InlineData("`a``")]
    [InlineData("<a")]
    [InlineData("&a")]
    [InlineData("|a")]
    [InlineData("a|\n-|\n")]
    [InlineData("> ")]
    [InlineData("- a\n")]
    [InlineData("[a]: b\n")]
    [InlineData("[a](hasana:task/1)")]
    [InlineData("http://a ")]
    [InlineData("a")]
    public void Formatting_a_file_ends_soon_after_its_time_is_over(string part)
    {
        string block = string.Concat(Enumerable.Repeat(part, PART_LENGTH / part.Length)) + "\n\n";
        string markdown = string.Concat(Enumerable.Repeat(block, FILE_LENGTH / block.Length));
        using CancellationTokenSource time = new(LIMIT);
        CancellationToken stop = time.Token;
        Stopwatch watch = Stopwatch.StartNew();

        Exception? stopped = Record.Exception(() => markdown.ParseMarkdown(ParseWork.Unlimited(stop)).ToHtml(new Dictionary<MentionLink, LinkedItem>(), stop));

        Assert.True(stopped is null or OperationCanceledException, $"Stopped by {stopped}.");
        Assert.True(watch.Elapsed < LIMIT + GRACE, $"Took {watch.Elapsed}.");
    }

    [Fact(DisableParallelization = true)]
    public void The_mentions_of_a_full_file_are_found_in_time()
    {
        MarkdownDocument document = string.Join("\n\n", Enumerable.Range(1, 45_000).Select(id => $"[](hasana:task/{id})")).ParseMarkdown(ParseWork.Unlimited(Ct));
        Stopwatch watch = Stopwatch.StartNew();

        Assert.Equal(45_000, document.Mentions().Count);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Took {watch.Elapsed}.");
    }

    [Fact]
    public void Work_told_to_stop_gives_no_document()
    {
        CancellationToken stopped = new(true);

        Assert.Throws<OperationCanceledException>(() => "a".ParseMarkdown(stopped));
        Assert.Throws<OperationCanceledException>(() => new MarkdownText { Stop = stopped }.TextOf("a"));
        Assert.Throws<OperationCanceledException>(() => new MarkdownText().ReplaceAttachments("a", new Dictionary<long, long?>(), stopped));
        Assert.Throws<OperationCanceledException>(() => "a".WithoutAttachments(stopped));
        Assert.Throws<OperationCanceledException>(() => "a".ParseMarkdown(Ct).ToHtml(new Dictionary<MentionLink, LinkedItem>(), stopped));
    }

    [Theory]
    [MemberData(nameof(UnevenTables))]
    public void A_text_whose_uneven_tables_need_too_many_cells_gets_few_of_them(string markdown)
    {
        Assert.InRange(markdown.ParseMarkdown(Ct).Descendants<TableCell>().Count(), 0, MAX_CELLS);
    }

    [Fact]
    public void A_table_that_needs_too_many_cells_stays_in_the_text_as_written()
    {
        string markdown = $"**Before**\n\n{Uneven(300, 400)}\n\n| a | b |\n|---|---|\n| 1 | 2 |";

        string html = markdown.ParseMarkdown(Ct).ToHtml(new Dictionary<MentionLink, LinkedItem>(), Ct);

        Assert.Equal(markdown, markdown.ToStoredMarkdown(Ct));
        Assert.Contains("<strong>Before</strong>", html);
        Assert.Contains(new string('|', 400), html);
        Assert.Equal(4, markdown.ParseMarkdown(Ct).Descendants<TableCell>().Count());
    }

    [Theory]
    [InlineData("| a | b | c | d | e |")]
    [InlineData("| `||||||||||||||||||||||||||||||||||||||||` | b |")]
    [InlineData(@"| \|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\|\| | b |")]
    [InlineData("a|b")]
    [InlineData("a | [b](https://example.com) | `c`")]
    public void A_long_ordinary_table_stays_a_table(string row)
    {
        const int rows = 3_000;
        string markdown = $"{string.Concat(Enumerable.Repeat("Words before it\n", 200))}\n| a | b |\n|---|---|\n| 1 | 2 |\n{string.Concat(Enumerable.Repeat(row + "\n", rows))}";

        Table table = Assert.Single(markdown.ParseMarkdown(Ct).Descendants<Table>());

        Assert.Equal(rows + 2, table.Count);
    }

    [Fact]
    public void A_table_right_under_long_prose_stays_a_table()
    {
        string markdown = $"{string.Concat(Enumerable.Repeat("Words before it\n", 5_000))}| {string.Join(" | ", Enumerable.Repeat("a", 20))} |\n{string.Concat(Enumerable.Repeat("|---", 20))}|\n| 1 |";

        Assert.Single(markdown.ParseMarkdown(Ct).Descendants<Table>());
    }

    public static TheoryData<string> UnevenTables() => new(
        Uneven(300, 400),
        Uneven(80, 90),
        string.Join("\n\n", Enumerable.Repeat(Uneven(150, 200), 10)),
        $"> {Uneven(300, 400).Replace("\n", "\n> ")}",
        $"a|b\n-|-\n{string.Concat(Enumerable.Repeat("|\n", 400))}{string.Concat(Enumerable.Repeat("| `\n` ", 400))}|",
        $"a|b\n-|-\n{string.Concat(Enumerable.Repeat("|\n", 400))}{string.Concat(Enumerable.Repeat("|\\\n", 400))}|",
        $"a|b\n-|-\n{string.Concat(Enumerable.Repeat("|\n", 300))}*{new string('|', 400)}*|");

    /// <summary>A table of <paramref name="rows" /> rows without a cell and one of <paramref name="columns" />.</summary>
    private static string Uneven(int rows, int columns) => $"a|b\n-|-\n{string.Concat(Enumerable.Repeat("|\n", rows))}{new string('|', columns)}";
}
