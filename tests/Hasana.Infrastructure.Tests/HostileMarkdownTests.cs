using System.Diagnostics;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;

namespace Hasana.Infrastructure.Tests;

public sealed class HostileMarkdownTests
{
    private const int FILE_LENGTH = 1024 * 1024;
    private const int PART_LENGTH = 64 * 1024 - 2;

    private static readonly TimeSpan LIMIT = TimeSpan.FromMilliseconds(200);

    /// <summary>How long after its limit work may still take, on a busy machine.</summary>
    private static readonly TimeSpan GRACE = TimeSpan.FromSeconds(4);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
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

        Exception? stopped = Record.Exception(() => markdown.ParseMarkdown(stop).ToHtml(new Dictionary<MentionLink, LinkedItem>(), stop));

        Assert.True(stopped is null or OperationCanceledException or ArgumentException, $"Stopped by {stopped}.");
        Assert.True(watch.Elapsed < LIMIT + GRACE, $"Took {watch.Elapsed}.");
    }

    [Fact]
    public void The_mentions_of_a_full_file_are_found_in_time()
    {
        MarkdownDocument document = string.Join("\n\n", Enumerable.Range(1, 45_000).Select(id => $"[](hasana:task/{id})")).ParseMarkdown(Ct);
        Stopwatch watch = Stopwatch.StartNew();

        Assert.Equal(45_000, document.Mentions().Count);

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(2), $"Took {watch.Elapsed}.");
    }

    [Fact]
    public void Work_told_to_stop_gives_no_document()
    {
        CancellationToken stopped = new(true);

        Assert.Throws<OperationCanceledException>(() => "a".ParseMarkdown(stopped));
        Assert.Throws<OperationCanceledException>(() => "a".ParseMarkdown(Ct).ToHtml(new Dictionary<MentionLink, LinkedItem>(), stopped));
    }
}
