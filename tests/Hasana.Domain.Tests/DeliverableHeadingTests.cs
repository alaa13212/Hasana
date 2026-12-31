using Hasana.Domain.Reviews;

namespace Hasana.Domain.Tests;

public sealed class DeliverableHeadingTests
{
    private static readonly (string Name, DeliverableCarries Carries) IMAGE = ("Image", DeliverableCarries.File);
    private static readonly (string Name, DeliverableCarries Carries) LINK = (string.Empty, DeliverableCarries.Link);

    [Fact]
    public void Later_deliverables_of_a_kind_without_a_name_are_numbered_and_one_with_a_name_is_not_counted() => Assert.Equal(
        ["Image", "Cover", "Image 2", "Link", "Image 3", "Link 2"],
        WordsOf((string.Empty, IMAGE), ("Cover", IMAGE), (string.Empty, IMAGE), (string.Empty, LINK), (string.Empty, IMAGE), (string.Empty, LINK)));

    [Fact]
    public void A_deliverable_added_last_leaves_the_others_as_they_were_and_removing_one_moves_the_later_up()
    {
        (string, (string, DeliverableCarries)?)[] asked = [(string.Empty, IMAGE), (string.Empty, IMAGE), (string.Empty, IMAGE)];

        Assert.Equal(["Image"], WordsOf(asked[..1]));
        Assert.Equal(["Image", "Image 2"], WordsOf(asked[..2]));
        Assert.Equal(["Image", "Image 2", "Image 3"], WordsOf(asked));
        Assert.Equal(["Image", "Image 2"], WordsOf(asked[1..]));
    }

    [Fact]
    public void A_deliverable_with_neither_name_nor_kind_goes_by_its_place_in_the_review()
    {
        IReadOnlyList<DeliverableHeading> headings = DeliverableHeading.ListOf([(string.Empty, null), ("Cover", null), (string.Empty, null)]);

        Assert.Equal([1, null, 3], headings.Select(heading => heading.Number));
        Assert.Equal([null, "Cover", null], headings.Select(heading => heading.GoesBy.Name));
    }

    [Fact]
    public void One_named_just_as_its_kind_is_numbered_among_those_without_a_name() =>
        Assert.Equal(["Image", "Image 2", "Image 3"], WordsOf(("Image", IMAGE), (string.Empty, IMAGE), ("image", IMAGE)));

    [Fact]
    public void Only_one_without_a_name_that_stands_alone_has_nothing_to_be_told_apart_by()
    {
        Assert.False(Assert.Single(DeliverableHeading.ListOf([(string.Empty, IMAGE)])).IsTelling);
        Assert.False(Assert.Single(DeliverableHeading.ListOf([(string.Empty, null)])).IsTelling);
        Assert.True(Assert.Single(DeliverableHeading.ListOf([("Cover", null)])).IsTelling);
        Assert.All(DeliverableHeading.ListOf([(string.Empty, IMAGE), (string.Empty, null)]), heading => Assert.True(heading.IsTelling));
    }

    private static IEnumerable<string> WordsOf(params (string Name, (string Name, DeliverableCarries Carries)? Kind)[] deliverables) =>
        DeliverableHeading.ListOf(deliverables).Select(heading => heading.Numbered(heading.GoesBy.Name ?? heading.GoesBy.Carries.ToString()!));
}
