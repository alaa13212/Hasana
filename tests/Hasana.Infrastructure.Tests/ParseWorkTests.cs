using Hasana.Application.Extensions;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

/// <summary>A text that takes too much work to read is plain text, the same on every computer.</summary>
public sealed class ParseWorkTests
{
    private const int LENGTH = TaskItem.MAX_DESCRIPTION_LENGTH;

    /// <summary>A table that is formatted, though it takes more than a first look.</summary>
    private static readonly string LONG_TABLE = $"|a|b|\n|-|-|\n{Fill("|1|2|\n", 40_000)}";

    private static readonly string TANGLED = Fill("[a](", LENGTH);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("[a](")]
    [InlineData("![a](")]
    [InlineData("[a]((")]
    [InlineData("[a](\\)")]
    [InlineData("[a](&")]
    public void A_text_of_links_never_closed_is_read_as_typed(string part)
    {
        string markdown = Fill(part, LENGTH);

        Assert.True(markdown.ParseMarkdown(Ct).IsReadAsPlainText());
        Assert.Equal(markdown, markdown.ToStoredMarkdown(Ct));
    }

    [Theory]
    [InlineData("\n")]
    [InlineData(" \n")]
    public void A_text_of_empty_lines_in_deep_lists_is_read_as_typed(string line)
    {
        string markdown = $"{Fill("- ", 98)}a\n{Fill(line, 99_000)}";

        Assert.True(markdown.ParseMarkdown(Ct).IsReadAsPlainText());
        Assert.Equal(markdown, markdown.ToStoredMarkdown(Ct));
    }

    [Theory]
    [InlineData("[](hasana:task/1)")]
    [InlineData("- [](hasana:task/1)\n")]
    [InlineData("See **the plan** and [the *site*](https://example.com/a_b) `now`, ok? ")]
    [InlineData("- a\n  - b\n    - c\n\n")]
    [InlineData("- [ ] a\n")]
    [InlineData("[a](https://example.com)\n")]
    public void A_full_text_of_ordinary_formatting_keeps_it(string part) => Assert.False(Fill(part, LENGTH).ParseMarkdown(Ct).IsReadAsPlainText());

    [Fact]
    public void A_mention_in_a_text_that_takes_too_much_work_is_stored_without_its_name_and_found()
    {
        string markdown = $"[Sara](hasana:person/1) {TANGLED}";

        string stored = markdown.ToStoredMarkdown(Ct);

        Assert.Equal($"[](hasana:person/1) {TANGLED}", stored);
        Assert.Equal([new MentionLink(MentionKind.Person, 1)], stored.Mentions(Ct));
    }

    [Fact]
    public void A_text_in_time_is_read_whole_whatever_stands_beside_it()
    {
        ReadText[] read = ReadText.ReadAll([LONG_TABLE, TANGLED, "**After**"], CancellationToken.None, Ct);

        Assert.Equal([(false, false), (true, false), (false, false)], read.Select(text => (text.Document.IsReadAsPlainText(), text.IsGivenUp)));
    }

    [Fact]
    public void A_text_without_time_left_is_given_up_and_an_ordinary_one_beside_it_is_not()
    {
        ReadText[] read = ReadText.ReadAll([LONG_TABLE, "**After**"], new CancellationToken(true), Ct);

        Assert.Equal([(true, true), (false, false)], read.Select(text => (text.Document.IsReadAsPlainText(), text.IsGivenUp)));
    }

    [Fact]
    public void Reading_ends_with_the_request() =>
        Assert.Throws<OperationCanceledException>(() => ReadText.ReadAll(["a"], CancellationToken.None, new CancellationToken(true)));

    private static string Fill(string part, int length) => string.Concat(Enumerable.Repeat(part, length / part.Length));
}
