using System.Diagnostics;
using Hasana.Application.Activity;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

public sealed class DescriptionDifferTests
{
    private static readonly MentionMarks MARKS = MentionMarks.Avoiding([]);

    private static readonly string[] PIECES = ["a", "b", "one two", " ", "\n", "\n\n", "- ", "\u00e9", "\U0001F600", "x,", "\u0643\u064E"];

    [Fact]
    public void Descriptions_that_match_but_for_their_line_endings_leave_one_folded_stretch()
    {
        DescriptionDiff diff = Compare("One\r\nTwo\r\nThree", "One\nTwo\nThree");

        Assert.Equal(3, Assert.Single(diff.Lines).Folded!.Count);
        Assert.False(diff.HasChanges());
    }

    [Fact]
    public void A_stretch_of_unchanged_lines_keeps_the_lines_it_folds()
    {
        DescriptionDiff diff = Compare("One\nTwo\nThree\nFour\nFive", "One\nTwo\nThree\nFour\nFive");

        Assert.Equal(["One", "Two", "Three", "Four", "Five"], Assert.Single(diff.Lines).Folded!.Select(line => string.Concat(line.Parts.Select(part => part.Text))));
    }

    [Fact]
    public void Whole_added_and_removed_lines_show_as_lines_of_that_kind_and_a_blank_one_is_a_line_with_no_parts()
    {
        DescriptionDiff diff = Compare("One\nThree", "One\nTwo\n\nThree");

        Assert.Equal(
            [(DiffKind.Same, [(DiffKind.Same, "One")]), (DiffKind.Added, [(DiffKind.Added, "Two")]), (DiffKind.Added, []), (DiffKind.Same, [(DiffKind.Same, "Three")])],
            diff.Lines.Select(line => (line.Kind, (IReadOnlyList<(DiffKind, string)>)line.Parts.Select(part => (part.Kind, part.Text)).ToList())));
    }

    [Theory]
    [InlineData("a\nb", "a\n\nb", DiffKind.Added)]
    [InlineData("a\n\nb", "a\nb", DiffKind.Removed)]
    [InlineData("a\n\n\nb", "a\n\nb", DiffKind.Removed)]
    public void An_added_or_removed_blank_line_is_a_line_of_that_kind_and_never_folded_away(string before, string after, DiffKind kind)
    {
        DescriptionDiff diff = Compare(before, after);

        Assert.True(diff.HasChanges());
        Assert.Equal(kind, Assert.Single(diff.Lines, line => line.Kind != DiffKind.Same).Kind);
    }

    [Fact]
    public void Joining_two_lines_shows_the_removed_line_break_and_the_text_either_side_as_unchanged()
    {
        DescriptionDiff diff = Compare("Hello.\nWorld", "Hello.World");

        Assert.True(diff.HasChanges());
        Assert.Equal([(DiffKind.Same, "Hello."), (DiffKind.Removed, "\n"), (DiffKind.Same, "World")], PartsOf(diff));
    }

    [Fact]
    public void Joining_two_lines_with_a_space_shows_the_line_break_removed_and_the_space_added()
    {
        DescriptionDiff diff = Compare("Front\nside", "Front side");

        Assert.Equal([(DiffKind.Same, "Front"), (DiffKind.Removed, "\n"), (DiffKind.Added, " "), (DiffKind.Same, "side")], PartsOf(diff));
        Assert.Single(diff.Lines);
    }

    [Fact]
    public void Removed_lines_stay_separate_lines_even_when_a_later_one_replaces_them()
    {
        (string Old, string New) rebuilt = Rebuilt(Lines("- a one\n- b two\n- c three", "- c three x"));

        Assert.Equal("- a one\n- b two\n- c three", rebuilt.Old);
        Assert.Equal("- c three x", rebuilt.New);
        Assert.DoesNotContain("one- b", string.Concat(PartsOf(Compare("- a one\n- b two\n- c three", "- c three x")).Where(part => part.Kind == DiffKind.Removed).Select(part => part.Text)));
    }

    [Fact]
    public void The_unchanged_and_removed_text_rebuilds_the_first_description_and_the_unchanged_and_added_the_second_for_any_two()
    {
        Random random = new(11);
        for (int round = 0; round < 1_000; round++)
        {
            string before = string.Concat(Enumerable.Range(0, random.Next(0, 14)).Select(_ => PIECES[random.Next(PIECES.Length)]));
            string after = random.Next(3) == 0 ? string.Concat(Enumerable.Range(0, random.Next(0, 14)).Select(_ => PIECES[random.Next(PIECES.Length)])) : Edited(before, random);

            (string Old, string New) rebuilt = Rebuilt(Lines(before, after));

            Assert.True((before, after) == rebuilt, $"Round {round}: {Show(before)} to {Show(after)} gave {Show(rebuilt.Old)} and {Show(rebuilt.New)}.");
        }
    }

    [Fact]
    public void A_rewritten_line_shows_the_words_that_changed_inside_it_in_Arabic_too()
    {
        DescriptionDiff diff = Compare("راجع التصميم قبل الخميس", "راجع التصميم قبل الأحد");

        Assert.Equal([(DiffKind.Same, "راجع التصميم قبل "), (DiffKind.Removed, "الخميس"), (DiffKind.Added, "الأحد")], PartsOf(diff));
    }

    [Theory]
    [InlineData("ok \U0001F600 x", "ok \U0001F601 x", "\U0001F600", "\U0001F601")]
    [InlineData("see \U0001D49C\U0001D4B7 now", "see \U0001D49C\U0001D4B8 now", "\U0001D49C\U0001D4B7", "\U0001D49C\U0001D4B8")]
    [InlineData("hi \U0001F468\u200D\U0001F469\u200D\U0001F467 now", "hi \U0001F468\u200D\U0001F469\u200D\U0001F466 now", "\U0001F468\u200D\U0001F469\u200D\U0001F467", "\U0001F468\u200D\U0001F469\u200D\U0001F466")]
    [InlineData("a \u0643\u064E\u062A\u064E\u0628\u064E b", "a \u0643\u064E\u062A\u064E\u0628\u0652 b", "\u0643\u064E\u062A\u064E\u0628\u064E", "\u0643\u064E\u062A\u064E\u0628\u0652")]
    public void A_changed_character_outside_the_basic_plane_a_joined_emoji_or_a_letter_with_marks_is_never_split(string before, string after, string removed, string added)
    {
        DescriptionDiff diff = Compare(before, after);

        Assert.Equal([removed], PartsOf(diff).Where(part => part.Kind == DiffKind.Removed).Select(part => part.Text));
        Assert.Equal([added], PartsOf(diff).Where(part => part.Kind == DiffKind.Added).Select(part => part.Text));
        Assert.All(PartsOf(diff), part => Assert.True(part.Text.EnumerateRunes().All(rune => rune.Value != 0xFFFD), part.Text));
    }

    [Fact]
    public void A_stretch_of_unchanged_lines_keeps_two_lines_of_context_either_side_and_a_short_one_is_not_folded()
    {
        string Text(string middle, int around) =>
            string.Join('\n', Enumerable.Range(1, around).Select(number => $"A{number}").Append(middle).Concat(Enumerable.Range(1, around).Select(number => $"B{number}")));

        DescriptionDiff longer = Compare(Text("old", 6), Text("new", 6));
        DescriptionDiff shorter = Compare(Text("old", 3), Text("new", 3));

        Assert.Equal(["A5", "A6", "old", "new", "B1", "B2"], longer.Lines.Where(line => line.Folded is null).Select(line => string.Concat(line.Parts.Select(part => part.Text))).Where(text => text.Length > 0));
        Assert.Equal([4, 4], longer.Lines.Where(line => line.Folded is not null).Select(line => line.Folded!.Count));
        Assert.DoesNotContain(shorter.Lines, line => line.Folded is not null);
    }

    [Fact]
    public void Private_marks_become_parts_of_their_kind_and_the_same_private_item_on_both_sides_is_unchanged()
    {
        string task = MARKS.Of(MentionKind.Task);
        string project = MARKS.Of(MentionKind.Project);

        DescriptionDiff diff = Compare($"See {task} now", $"See {task} {project} now");

        Assert.Equal([MentionKind.Task, MentionKind.Project], diff.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null).Select(part => part.PrivateKind!.Value));
        Assert.Equal([DiffKind.Same, DiffKind.Added], diff.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null).Select(part => part.Kind));
    }

    [Fact]
    public void Marks_are_never_one_the_texts_already_hold()
    {
        string first = MentionMarks.Avoiding([]).Of(MentionKind.Person);

        MentionMarks marks = MentionMarks.Avoiding([$"typed {first} here"]);

        Assert.DoesNotContain(first, Enum.GetValues<MentionKind>().Select(marks.Of));
        Assert.Equal(6, Enum.GetValues<MentionKind>().Select(marks.Of).Distinct().Count());
    }

    [Fact]
    public void Two_descriptions_with_nothing_in_common_are_shown_whole_and_quickly_however_long()
    {
        string before = string.Join('\n', Enumerable.Range(0, 20_000).Select(number => $"old {number}"));
        string after = string.Join('\n', Enumerable.Range(0, 20_000).Select(number => $"new {number} extra"));
        Stopwatch clock = Stopwatch.StartNew();

        DescriptionDiff diff = Compare(before, after);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
        Assert.Equal(40_000, diff.Lines.Count);
        Assert.All(diff.Lines.Take(20_000), line => Assert.Equal(DiffKind.Removed, line.Kind));
    }

    [Fact]
    public void A_small_change_in_a_very_long_description_is_found_quickly()
    {
        string lines = string.Join('\n', Enumerable.Range(0, 10_000).Select(number => $"Line number {number} of the plan"));
        Stopwatch clock = Stopwatch.StartNew();

        DescriptionDiff diff = Compare(lines, lines.Replace("Line number 5000 ", "Line five thousand "));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
        Assert.Equal([(DiffKind.Removed, "number"), (DiffKind.Added, "five"), (DiffKind.Removed, "5000"), (DiffKind.Added, "thousand")], PartsOf(diff).Where(part => part.Kind != DiffKind.Same));
    }

    [Fact]
    public void A_small_change_in_one_very_long_line_is_found_in_well_under_a_second()
    {
        string line = string.Concat(Enumerable.Repeat("x ", 49_500));
        Stopwatch clock = Stopwatch.StartNew();

        DescriptionDiff diff = Compare(line + "end", line + "finish");

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"Took {clock.Elapsed}.");
        Assert.Equal([(DiffKind.Removed, "end"), (DiffKind.Added, "finish")], PartsOf(diff).Where(part => part.Kind != DiffKind.Same));
    }

    [Fact]
    public void A_rewritten_stretch_far_longer_than_the_limit_is_shown_as_whole_lines_quickly()
    {
        string before = string.Concat(Enumerable.Range(0, 300_000).Select(number => $"alpha{number % 7} "));
        string after = before + "finish";
        Stopwatch clock = Stopwatch.StartNew();

        DescriptionDiff diff = Compare(before, after);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"Took {clock.Elapsed}.");
        Assert.Equal([DiffKind.Removed, DiffKind.Added], diff.Lines.Select(line => line.Kind));
    }

    [Fact]
    public void A_comparison_that_is_cancelled_stops()
    {
        using CancellationTokenSource cancelled = new();
        cancelled.Cancel();

        Assert.Throws<OperationCanceledException>(() => DescriptionDiffer.Compare(new NamedDescriptions("a b c\nd", "a b x\ne", MARKS), cancelled.Token));
    }

    private static string Edited(string text, Random random)
    {
        int at = random.Next(text.Length + 1);
        int length = Math.Min(random.Next(0, 4), text.Length - at);
        return text[..at] + PIECES[random.Next(PIECES.Length)] + text[(at + length)..];
    }

    private static string Show(string text) => text.Replace("\n", "\\n");

    private static DescriptionDiff Compare(string before, string after) => DescriptionDiffer.Compare(new NamedDescriptions(before, after, MARKS), CancellationToken.None);

    private static List<DiffLine> Lines(string before, string after) => DescriptionDiffer.Lines(new NamedDescriptions(before, after, MARKS), CancellationToken.None);

    private static (string Old, string New) Rebuilt(List<DiffLine> lines) =>
        (string.Join('\n', lines.Where(line => line.Kind != DiffKind.Added).Select(line => string.Concat(line.Parts.Where(part => part.Kind != DiffKind.Added).Select(part => part.Text)))),
            string.Join('\n', lines.Where(line => line.Kind != DiffKind.Removed).Select(line => string.Concat(line.Parts.Where(part => part.Kind != DiffKind.Removed).Select(part => part.Text)))));

    private static IReadOnlyList<(DiffKind Kind, string Text)> PartsOf(DescriptionDiff diff) =>
        diff.Lines.SelectMany(line => line.Parts).Select(part => (part.Kind, part.Text)).ToList();
}
