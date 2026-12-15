using Hasana.Domain.Search;

namespace Hasana.Domain.Tests;

public sealed class SearchFoldingTests
{
    [Fact]
    public void Text_is_lowercased_and_Arabic_Indic_and_Eastern_digits_become_Western_ones()
    {
        Assert.Equal("login page 2026 and 45", SearchFolding.Index("Login PAGE ٢٠٢٦ and ۴۵"));
    }

    [Fact]
    public void An_Arabic_word_is_kept_and_stored_again_without_its_attached_prefixes()
    {
        string indexed = SearchFolding.Index("والكتاب بالمدرسة للطلاب");

        Assert.Equal(["والكتاب", "بالمدرسة", "للطلاب", "كتاب", "مدرسة", "طلاب"], indexed.Split(['\n', ' '], StringSplitOptions.RemoveEmptyEntries));
    }

    [Fact]
    public void A_word_is_not_stripped_when_less_than_three_letters_would_be_left()
    {
        Assert.Equal("بيت", SearchFolding.Index("بيت"));
    }

    [Fact]
    public void Text_inside_mentions_and_inline_attachments_is_not_indexed()
    {
        string indexed = SearchFolding.Index("Ask [@Sara Nasser](hasana:person/4) about ![secret plan](hasana:attachment/9) and [the docs](https://example.com/docs)");

        Assert.DoesNotContain("sara", indexed);
        Assert.DoesNotContain("secret", indexed);
        Assert.DoesNotContain("hasana", indexed);
        Assert.Contains("ask", indexed);
        Assert.Contains("the docs", indexed);
    }

    [Fact]
    public void A_mention_with_an_unknown_kind_or_a_broken_id_is_left_out_too()
    {
        Assert.DoesNotContain("hidden", SearchFolding.Index("[hidden](hasana:task/abc) [hidden](hasana:nothing/1)"));
    }

    [Fact]
    public void The_words_of_a_query_are_folded_each_with_its_spellings_and_cut_to_a_few()
    {
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms("  Login،  للكتاب ٣  login ");

        Assert.Equal([["login"], ["للكتاب", "كتاب"], ["3"]], terms.Select(term => term.Variants));
        Assert.Equal(8, SearchFolding.Terms("a b c d e f g h i j k").Count);
        Assert.Empty(SearchFolding.Terms("  ,, ؟ "));
        Assert.Empty(SearchFolding.Terms(null));
    }
}
