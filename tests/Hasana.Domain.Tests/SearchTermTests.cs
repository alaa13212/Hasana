using Hasana.Domain.Search;

namespace Hasana.Domain.Tests;

public sealed class SearchTermTests
{
    [Theory]
    [InlineData("emials", "emails")]
    [InlineData("تقرير", "تقرري")]
    public void A_word_has_the_word_it_stands_for_among_its_swapped_spellings(string typed, string meant) =>
        Assert.Contains(meant, SearchFolding.Terms(typed).Single().Swapped()!.Variants);

    [Fact]
    public void Each_pair_of_different_neighbours_is_swapped_once() =>
        Assert.Equal(["ekep", "keep", "kepe"], new SearchTerm(["keep"]).Swapped()!.Variants.Append("keep").Order(StringComparer.Ordinal));

    [Theory]
    [InlineData("bug")]
    [InlineData("aaaa")]
    [InlineData("abcdefghijklmnopqrstuvwxyz")]
    public void A_word_too_short_too_long_or_of_one_letter_has_none(string typed) => Assert.Null(new SearchTerm([typed]).Swapped());
}
