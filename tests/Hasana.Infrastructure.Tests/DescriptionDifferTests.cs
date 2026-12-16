using System.Diagnostics;
using Hasana.Application.Activity;
using Hasana.Domain.Comments;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

public sealed class DescriptionDifferTests
{
    [Fact]
    public void Descriptions_that_match_but_for_their_line_endings_leave_one_collapsed_stretch()
    {
        DescriptionDiff diff = DescriptionDiffer.Compare("One\r\nTwo\r\nThree", "One\nTwo\nThree");

        Assert.Equal(3, Assert.Single(diff.Lines).HiddenLines);
    }

    [Fact]
    public void Whole_added_and_removed_lines_show_as_lines_and_a_blank_line_is_a_line_with_no_parts()
    {
        DescriptionDiff diff = DescriptionDiffer.Compare("One\nThree", "One\nTwo\n\nThree");

        Assert.Equal([[(DiffKind.Same, "One")], [(DiffKind.Added, "Two")], [], [(DiffKind.Same, "Three")]],
            diff.Lines.Select(line => line.Parts.Select(part => (part.Kind, part.Text)).ToList()));
    }

    [Fact]
    public void A_rewritten_line_shows_the_words_that_changed_inside_it_in_Arabic_too()
    {
        DescriptionDiff diff = DescriptionDiffer.Compare("راجع التصميم قبل الخميس", "راجع التصميم قبل الأحد");

        Assert.Equal([(DiffKind.Same, "راجع التصميم قبل "), (DiffKind.Removed, "الخميس"), (DiffKind.Added, "الأحد")], PartsOf(diff));
    }

    [Fact]
    public void Joining_two_lines_shows_one_line_with_the_new_space_added()
    {
        DescriptionDiff diff = DescriptionDiffer.Compare("Front\nside", "Front side");

        Assert.Equal([(DiffKind.Same, "Front"), (DiffKind.Added, " "), (DiffKind.Same, "side")], PartsOf(diff));
        Assert.Single(diff.Lines);
    }

    [Fact]
    public void A_stretch_of_unchanged_lines_keeps_two_lines_of_context_either_side_and_a_short_one_is_not_collapsed()
    {
        string Text(string middle, int around) =>
            string.Join('\n', Enumerable.Range(1, around).Select(number => $"A{number}").Append(middle).Concat(Enumerable.Range(1, around).Select(number => $"B{number}")));

        DescriptionDiff longer = DescriptionDiffer.Compare(Text("old", 6), Text("new", 6));
        DescriptionDiff shorter = DescriptionDiffer.Compare(Text("old", 3), Text("new", 3));

        Assert.Equal(["A5", "A6", "old", "new", "B1", "B2"], longer.Lines.Where(line => line.HiddenLines == 0).Select(line => string.Concat(line.Parts.Select(part => part.Text))).Where(text => text.Length > 0));
        Assert.Equal([4, 4], longer.Lines.Where(line => line.HiddenLines > 0).Select(line => line.HiddenLines));
        Assert.DoesNotContain(shorter.Lines, line => line.HiddenLines > 0);
    }

    [Fact]
    public void Private_marks_become_parts_of_their_kind_and_the_same_private_item_on_both_sides_is_unchanged()
    {
        string task = PrivateMark.Of(MentionKind.Task).ToString();
        string project = PrivateMark.Of(MentionKind.Project).ToString();

        DescriptionDiff diff = DescriptionDiffer.Compare($"See {task} now", $"See {task} {project} now");

        Assert.Equal([MentionKind.Task, MentionKind.Project], diff.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null).Select(part => part.PrivateKind!.Value));
        Assert.Equal([DiffKind.Same, DiffKind.Added], diff.Lines.SelectMany(line => line.Parts).Where(part => part.PrivateKind is not null).Select(part => part.Kind));
    }

    [Fact]
    public void Two_descriptions_with_nothing_in_common_are_shown_whole_and_quickly_however_long()
    {
        string before = string.Join('\n', Enumerable.Range(0, 20_000).Select(number => $"old {number}"));
        string after = string.Join('\n', Enumerable.Range(0, 20_000).Select(number => $"new {number} extra"));
        Stopwatch clock = Stopwatch.StartNew();

        DescriptionDiff diff = DescriptionDiffer.Compare(before, after);

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
        Assert.Equal(40_000, diff.Lines.Count);
        Assert.All(diff.Lines.Take(20_000), line => Assert.Equal(DiffKind.Removed, Assert.Single(line.Parts).Kind));
    }

    [Fact]
    public void A_small_change_in_a_very_long_description_is_found_quickly()
    {
        string lines = string.Join('\n', Enumerable.Range(0, 10_000).Select(number => $"Line number {number} of the plan"));
        Stopwatch clock = Stopwatch.StartNew();

        DescriptionDiff diff = DescriptionDiffer.Compare(lines, lines.Replace("Line number 5000 ", "Line five thousand "));

        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(5), $"Took {clock.Elapsed}.");
        Assert.Equal([(DiffKind.Removed, "number"), (DiffKind.Added, "five"), (DiffKind.Removed, "5000"), (DiffKind.Added, "thousand")], PartsOf(diff).Where(part => part.Kind != DiffKind.Same));
    }

    [Fact]
    public void The_steps_of_a_script_turn_the_first_list_into_the_second_for_any_two_lists()
    {
        Random random = new(7);
        for (int round = 0; round < 300; round++)
        {
            string[] before = Enumerable.Range(0, random.Next(0, 25)).Select(_ => random.Next(0, 6).ToString()).ToArray();
            string[] after = Enumerable.Range(0, random.Next(0, 25)).Select(_ => random.Next(0, 6).ToString()).ToArray();

            IReadOnlyList<Edit> script = EditScript.Between(new EditSearch<string>(before, after, 1_000));

            List<string> rebuilt = script.Where(edit => edit.Kind != EditKind.Remove).Select(edit => edit.Kind == EditKind.Add ? after[edit.Index] : before[edit.Index]).ToList();
            Assert.Equal(after, rebuilt);
            Assert.Equal(before, script.Where(edit => edit.Kind != EditKind.Add).Select(edit => before[edit.Index]));
        }
    }

    private static IReadOnlyList<(DiffKind Kind, string Text)> PartsOf(DescriptionDiff diff) =>
        diff.Lines.SelectMany(line => line.Parts).Select(part => (part.Kind, part.Text)).ToList();
}
