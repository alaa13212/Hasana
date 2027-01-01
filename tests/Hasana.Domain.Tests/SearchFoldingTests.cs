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
    public void Text_is_split_into_words_at_every_character_that_is_not_a_letter_or_a_digit()
    {
        Assert.Equal("final report docx docs report x done meeting", SearchFolding.Index("final_report.docx", "docs/report/x", "done.Meeting"));
    }

    [Fact]
    public void An_Arabic_word_is_kept_and_stored_again_without_each_way_its_prefixes_may_be_attached()
    {
        string[] words = SearchFolding.Index("والكتاب بالمدرسة للطلاب").Split(' ');

        Assert.Equal(["والكتاب", "بالمدرسة", "للطلاب"], words[..3]);
        Assert.Contains("كتاب", words);
        Assert.Contains("مدرسة", words);
        Assert.Contains("طلاب", words);
    }

    [Fact]
    public void A_word_is_not_stripped_when_too_little_would_be_left()
    {
        Assert.Equal("بيت", SearchFolding.Index("بيت"));
        Assert.Equal("ولد", SearchFolding.Index("ولد"));
    }

    [Theory]
    [InlineData("وكتاب", "الكتاب")]
    [InlineData("وبرنامج", "البرنامج")]
    [InlineData("وبطاقة", "البطاقة")]
    [InlineData("ولقاء", "اللقاء")]
    [InlineData("البرنامج", "وبرنامج")]
    [InlineData("اللغة", "للغة")]
    [InlineData("اليد", "يد")]
    [InlineData("كتاب", "بكتاب")]
    [InlineData("برنامج", "بالبرنامج")]
    public void A_typed_Arabic_word_has_a_spelling_that_starts_a_word_of_the_text_it_must_find(string typed, string text)
    {
        IReadOnlyList<string> variants = SearchFolding.Terms(typed).Single().Variants;
        string[] stored = SearchFolding.Index(text).Split(' ');

        Assert.Contains(variants, variant => stored.Any(word => word.StartsWith(variant, StringComparison.Ordinal)));
    }

    [Fact]
    public void A_typed_Arabic_word_does_not_start_with_its_own_first_letter_taken_off()
    {
        Assert.Equal(["كتاب"], SearchFolding.Terms("كتاب").Single().Variants);
    }

    [Fact]
    public void The_words_of_a_query_are_folded_each_with_its_spellings_and_none_is_dropped()
    {
        IReadOnlyList<SearchTerm> terms = SearchFolding.Terms("  Login،  للكتاب ٣  login ");

        Assert.Equal([["login"], ["للكتاب", "كتاب", "لكتاب"], ["3"]], terms.Select(term => term.Variants));
        Assert.Equal(26, SearchFolding.Terms("a b c d e f g h i j k l m n o p q r s t u v w x y z").Count);
        Assert.Equal(new string('x', 100), Assert.Single(SearchFolding.Terms(new string('x', 100))).Variants[0]);
        Assert.Empty(SearchFolding.Terms("  ,, ؟ "));
        Assert.Empty(SearchFolding.Terms(null));
    }

    [Fact]
    public void A_search_looks_for_the_first_twenty_different_words()
    {
        Assert.Equal("abcdefghijklmnopqrst".Select(letter => letter.ToString()), SearchFolding.SearchTerms("a A b c d e f g h i j k l m n o p q r s t u v w x y z").Select(term => term.Variants[0]));
    }

    [Theory]
    [InlineData("Add the refund window", "refund", "refund")]
    [InlineData("Two Refunds due", "refund", "Refunds")]
    [InlineData("See /docs/unrefunded", "refund", "unrefunded")]
    [InlineData("It was refunded", "refunding", "refunded")]
    [InlineData("Meet at the CAFÉ later", "cafe", "CAFÉ")]
    [InlineData("مراجعة المرتجعات اليوم", "مرتجعات", "المرتجعات")]
    [InlineData("صفحة مرتجعات", "المرتجعات", "مرتجعات")]
    [InlineData("مراجعة المُرتجَعات اليوم", "مرتجعات", "المُرتجَعات")]
    [InlineData("مراجعة المرتجعات اليوم", "مُرتجَعات", "المرتجعات")]
    [InlineData("Room ٤٥", "45", "٤٥")]
    public void A_word_is_found_where_it_is_written(string text, string typed, string expected)
    {
        Range? found = SearchFolding.Find(text, SearchFolding.Terms(typed).Single());

        Assert.Equal(expected, text[found!.Value]);
    }

    [Theory]
    [InlineData("Add the window", "refund")]
    [InlineData("Fire alarm", "re")]
    [InlineData("", "refund")]
    public void A_word_that_is_not_there_is_not_found(string text, string typed)
    {
        Assert.Null(SearchFolding.Find(text, SearchFolding.Terms(typed).Single()));
    }

    [Theory]
    [InlineData("Store revamp", "re", "re")]
    [InlineData("Economy rebalance", "re", "re")]
    [InlineData("Design the cover", "cover des", "Des", "cover")]
    [InlineData("Redesign", "design redes", "Redesign")]
    [InlineData("Café menu", "cafe", "Café")]
    [InlineData("Cafe\u0301 menu", "cafe", "Cafe\u0301")]
    [InlineData("تصميم المشروع", "تصم", "تصميم")]
    [InlineData("تصميم المشروع", "مشروع", "المشروع")]
    [InlineData("Design", "zzz")]
    public void The_letters_of_what_was_typed_are_found_in_a_name_and_an_Arabic_word_stays_whole(string name, string typed, params string[] letters)
    {
        Assert.Equal(letters, SearchFolding.FindLetters(name, SearchFolding.SearchTerms(typed)).Select(range => name[range]));
    }
}
