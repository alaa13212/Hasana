using Hasana.Application.Refusals;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.RichText;
using Hasana.Infrastructure.Search;

namespace Hasana.Infrastructure.Tests;

public sealed class TextLimitTests
{
    private const int LENGTH = TaskItem.MAX_DESCRIPTION_LENGTH;
    private const string MENTION = "[](hasana:task/1)";

    private static readonly IMarkdownText MARKDOWN = new MarkdownText();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void A_full_text_of_mentions_with_the_longest_names_is_stored()
    {
        string typed = Times($"[#1 {new string('n', TaskItem.MAX_NAME_LENGTH)}](hasana:task/1)", LENGTH / MENTION.Length);

        Assert.Equal(Times(MENTION, LENGTH / MENTION.Length), TextLimit.OF_DESCRIPTION.Store(typed, MARKDOWN, Ct).Value);
    }

    [Fact]
    public void A_full_checklist_is_stored() => Assert.Equal(Times("- a\n", LENGTH / 4), TextLimit.OF_DESCRIPTION.Store(Times("- [ ] a\n", LENGTH / 4), MARKDOWN, Ct).Value);

    [Theory]
    [InlineData("a")]
    [InlineData("|")]
    [InlineData("[a\n---\n](hasana:task/1)")]
    [InlineData("[a](https://example.com)")]
    public void A_text_far_too_long_is_refused_without_being_read(string part)
    {
        string typed = Times(part, LENGTH * 2 / part.Length + 1);

        Assert.Equal(Refusal.DescriptionTooLong, Assert.Throws<RefusedException>(() => TextLimit.OF_DESCRIPTION.Store(typed, new UnreadMarkdown(), Ct)).Reason);
        Assert.Equal(Refusal.DescriptionTooLong, Assert.Throws<RefusedException>(() => TextLimit.OF_DESCRIPTION.Read(typed, new UnreadMarkdown(), Ct)).Reason);
    }

    [Fact]
    public void Texts_that_each_fit_but_are_far_too_long_together_are_refused()
    {
        string full = new('a', LENGTH);

        TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether([full, full, new string('a', LENGTH + 1)]);

        Assert.Equal(Refusal.AnswersTooLong, Assert.Throws<RefusedException>(() => TextLimit.OF_FORM_ANSWERS.RequireNotTooLongTogether([full, full, "a"])).Reason);
    }

    private static string Times(string part, int count) => string.Concat(Enumerable.Repeat(part, count));

    /// <summary>Fails when a text is read.</summary>
    private sealed class UnreadMarkdown : IMarkdownText
    {
        public string TextOf(string? markdown) => throw new InvalidOperationException("Read a text.");

        public string ToStoredMarkdown(string markdown, CancellationToken cancellationToken) => throw new InvalidOperationException("Read a text.");

        public string ReplaceAttachments(string markdown, IReadOnlyDictionary<long, long?> replacements, CancellationToken cancellationToken) => throw new InvalidOperationException("Read a text.");
    }
}
