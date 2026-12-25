using System.Collections;
using Hasana.Application.Extensions;
using Hasana.Application.RichText;
using Hasana.Domain.Comments;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;
using Markdig.Syntax;
using Microsoft.Extensions.Time.Testing;

namespace Hasana.Infrastructure.Tests;

/// <summary>A text that takes too much work to read is plain text, the same on every computer.</summary>
public sealed class ParseWorkTests
{
    private const int LENGTH = TaskItem.MAX_DESCRIPTION_LENGTH;

    /// <summary>Code in C, not marked as code and without an empty line.</summary>
    private const string CODE = """
                                static int find_entry(struct table *table, const char *key, size_t len) {
                                  struct entry *e = table->entries[hash(key) & table->mask];
                                  for (; e != NULL; e = e->next)
                                    if (e->len == len && memcmp(e->key, key, len) == 0) return *e->value + offsets[e->index];
                                  *table->last_error = ERR_NOT_FOUND;
                                }

                                """;

    /// <summary>A table that is formatted, though it takes more than a first look.</summary>
    private static readonly string LONG_TABLE = $"|a|b|\n|-|-|\n{Fill("|1|2|\n", 40_000)}";

    private static readonly string TANGLED = Fill("[a](", LENGTH);

    /// <summary>A table that takes a little more than a first look.</summary>
    private static readonly string SHORT_TABLE = $"|a|b|\n|-|-|\n{Fill("|1|2|\n", 10_000)}";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly FakeTimeProvider _clock = new();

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
    [InlineData("MY_APP_SETTING_1=some_value_1\n")]
    [InlineData("the snake_case_name of a_b and __init__ ")]
    [InlineData("[INFO] args[0] = list[2] and [note]\n")]
    [InlineData("a * b + c*d = e_f [1, 2] * x\n")]
    [InlineData("2026-12-24 10:00:12 [INFO] [worker-3] job_id=71 path=/var/log/app_71.log *done* took 12ms\n")]
    [InlineData(CODE)]
    [InlineData("هذا **نص** عربي مع [رابط](https://example.com/a) و_كلمة_ أخرى، وقائمة. ")]
    [InlineData("هذا نص عربي طويل (مثال) [ملاحظة] رقم ١٢٣\n")]
    public void A_full_text_of_ordinary_formatting_keeps_it(string part) => Assert.False(Fill(part, LENGTH).ParseMarkdown(Ct).IsReadAsPlainText());

    [Fact]
    public void A_mention_in_a_text_that_takes_too_much_work_is_stored_without_its_name_and_found()
    {
        string markdown = $"[Sara](hasana:person/1) {TANGLED}";

        string stored = markdown.ToStoredMarkdown(Ct);

        Assert.Equal($"[](hasana:person/1) {TANGLED}", stored);
        Assert.Equal([new MentionLink(MentionKind.Person, 1)], stored.Mentions(Ct));
    }

    [Theory]
    [InlineData("| **Sara Ahmed** | [](hasana:person/12) |\n")]
    [InlineData("| **Sara Ahmed** | **In progress** | 12 days | Spring release |\n")]
    [InlineData("|1|2|\n")]
    [InlineData("|[a](https://example.com)|`b`|\n")]
    public void A_full_ordinary_table_keeps_its_formatting(string row) =>
        Assert.False($"|a|b|c|d|\n|-|-|-|-|\n{Fill(row, LENGTH - 20)}".ParseMarkdown(Ct).IsReadAsPlainText());

    [Fact]
    public void A_long_table_dense_with_emphasis_is_read_as_typed() =>
        Assert.True($"|a|b|c|d|\n|-|-|-|-|\n{Fill("| **ab** | **cd** | 12 | x_y |\n", 70_000)}".ParseMarkdown(Ct).IsReadAsPlainText());

    [Theory]
    [InlineData("[", "]")]
    [InlineData("[a ", "]")]
    [InlineData("*a ", "a\n")]
    public void A_text_of_marks_inside_each_other_takes_too_much_work(string open, string close)
    {
        string part = $"{Fill(open, 3_000 * open.Length)}{Fill(close, 3_000 * close.Length)}\n\n";
        ParseWork work = ParseWork.Limited(Ct);

        Fill(part, LENGTH).ParseMarkdown(work);

        Assert.True(work.IsOver);
    }

    [Theory]
    [InlineData("[a](")]
    [InlineData("*a ")]
    [InlineData("[](hasana:a \"")]
    [InlineData("[a]: b\n")]
    public void A_text_from_outside_that_takes_too_much_work_is_a_block_of_code_with_its_words_read(string part)
    {
        string markdown = Fill(part, LENGTH);

        StoredText stored = markdown.WithoutHasanaLinks(ParseWork.FromOutside(Ct));

        Assert.Equal(($"```\n{markdown}\n```", markdown), (stored.Value, stored.Words));
        Assert.IsType<FencedCodeBlock>(Assert.Single(stored.Value.ParseMarkdown(ParseWork.InRound(0, Ct))));
    }

    [Theory]
    [InlineData("See **the plan** and [the *site*](https://example.com/a_b) `now`, ok? ")]
    [InlineData("- a\n  - b\n    - c\n\n")]
    [InlineData("2026-12-24 10:00:12 [INFO] [worker-3] job_id=71 path=/var/log/app_71.log *done* took 12ms\n")]
    [InlineData("هذا **نص** عربي مع [رابط](https://example.com/a) و_كلمة_ أخرى، وقائمة. ")]
    [InlineData("- buy the milk and the bread\n")]
    public void A_full_text_of_ordinary_formatting_from_outside_is_stored_as_typed(string part)
    {
        string markdown = Fill(part, LENGTH);
        ParseWork work = ParseWork.FromOutside(Ct);
        markdown.ParseMarkdown(work);

        StoredText stored = markdown.WithoutHasanaLinks(work);

        Assert.Equal((markdown, markdown.ParseMarkdown(Ct).PlainText()), (stored.Value, stored.Words));
    }

    [Fact]
    public void A_text_in_time_is_read_whole_whatever_stands_beside_it()
    {
        ReadText[] read = ReadText.ReadAll([LONG_TABLE, TANGLED, "**After**"], TimeOf(TimeSpan.FromSeconds(3)), Ct);

        Assert.Equal([(false, false), (true, false), (false, false)], read.Select(text => (text.Document.IsReadAsPlainText(), text.IsGivenUp)));
    }

    [Fact]
    public void A_text_without_time_left_is_given_up_and_an_ordinary_one_beside_it_is_not()
    {
        ReadText[] read = ReadText.ReadAll([LONG_TABLE, "**After**"], TimeOf(TimeSpan.Zero), Ct);

        Assert.Equal([(true, true), (false, false)], read.Select(text => (text.Document.IsReadAsPlainText(), text.IsGivenUp)));
    }

    [Fact]
    public void A_text_that_takes_less_work_is_read_before_a_tangled_one_ahead_of_it()
    {
        List<string> asked = new();

        ReadText[] read = ReadText.ReadAll(new WatchedTexts([TANGLED, SHORT_TABLE], asked.Add), TimeOf(TimeSpan.FromSeconds(3)), Ct);

        Assert.False(read[1].Document.IsReadAsPlainText());
        Assert.Equal(2, asked.Count(text => text == SHORT_TABLE));
        Assert.True(asked.LastIndexOf(SHORT_TABLE) < asked.LastIndexOf(TANGLED));
    }

    [Fact]
    public void Time_spent_on_ordinary_texts_is_not_taken_from_slow_ones()
    {
        SlowReadTime time = TimeOf(TimeSpan.FromSeconds(3));
        WatchedTexts texts = new(["**Before**", LONG_TABLE], text => _clock.Advance(TimeSpan.FromSeconds(text == LONG_TABLE ? 0 : 5)));

        Assert.All(Enumerable.Range(0, 2), _ => Assert.False(ReadText.ReadAll(texts, time, Ct)[1].IsGivenUp));
    }

    [Fact]
    public void Slow_texts_share_their_time()
    {
        SlowReadTime time = TimeOf(TimeSpan.FromSeconds(3));
        time.Spend(_ => _clock.Advance(TimeSpan.FromSeconds(2)), Ct);
        Assert.False(ReadText.ReadAll([LONG_TABLE], time, Ct)[0].IsGivenUp);

        time.Spend(_ => _clock.Advance(TimeSpan.FromSeconds(2)), Ct);
        Assert.True(ReadText.ReadAll([LONG_TABLE], time, Ct)[0].IsGivenUp);
    }

    [Fact]
    public void Reading_ends_with_the_request() =>
        Assert.Throws<OperationCanceledException>(() => ReadText.ReadAll(["a"], TimeOf(TimeSpan.FromSeconds(3)), new CancellationToken(true)));

    private SlowReadTime TimeOf(TimeSpan limit) => new(limit, _clock);

    private static string Fill(string part, int length) => string.Concat(Enumerable.Repeat(part, length / part.Length));

    /// <summary>Texts that tell <paramref name="asked" /> of each one taken.</summary>
    private sealed class WatchedTexts(IReadOnlyList<string> texts, Action<string> asked) : IReadOnlyList<string>
    {
        public int Count => texts.Count;

        public string this[int index]
        {
            get
            {
                asked(texts[index]);
                return texts[index];
            }
        }

        public IEnumerator<string> GetEnumerator() => texts.GetEnumerator();

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
