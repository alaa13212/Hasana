using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

/// <summary>The direction each part of a rich text shows in.</summary>
public sealed class TextDirectionTests
{
    private static readonly (MentionLink Link, LinkedItem Item)[] SARA = [(new MentionLink(MentionKind.Person, 1), new LinkedItem("Sara Ali", null))];

    [Fact]
    public void An_Arabic_update_under_an_English_heading_shows_each_part_in_its_own_direction()
    {
        string html = Render("## Summary\n\nأنهينا الربط مع النظام.\n\n- إصلاح الدخول\n- نشر النسخة\n\n> رأي العميل ممتاز\n\n| المهمة | الحالة |\n|---|---|\n| الدخول | منتهية |\n\nThe release is on Sunday.");

        Assert.Equal(
            """
            <h2 dir="ltr">Summary</h2>
            <p dir="rtl">أنهينا الربط مع النظام.</p>
            <ul dir="rtl">
            <li>إصلاح الدخول</li>
            <li>نشر النسخة</li>
            </ul>
            <blockquote dir="rtl">
            <p dir="rtl">رأي العميل ممتاز</p>
            </blockquote>
            <table dir="rtl">
            <thead>
            <tr>
            <th dir="rtl">المهمة</th>
            <th dir="rtl">الحالة</th>
            </tr>
            </thead>
            <tbody>
            <tr>
            <td dir="rtl">الدخول</td>
            <td dir="rtl">منتهية</td>
            </tr>
            </tbody>
            </table>
            <p dir="ltr">The release is on Sunday.</p>

            """.ReplaceLineEndings("\n"), html);
    }

    [Theory]
    [InlineData("React هي المكتبة التي نستخدمها", "rtl")]
    [InlineData("`dotnet test` يشغل الاختبارات", "rtl")]
    [InlineData("[@Sara](hasana:person/1) راجعت التصميم", "rtl")]
    [InlineData("https://example.com/a صفحة المشروع", "rtl")]
    [InlineData("<https://example.com/a> صفحة", "rtl")]
    [InlineData("أحمد joined the platform team today", "ltr")]
    [InlineData("**أحمد** joined the *platform* team", "ltr")]
    [InlineData("[موقع المشروع](https://example.com/very/long/english/address)", "rtl")]
    public void A_sentence_takes_its_direction_from_its_words_not_its_first_letter(string markdown, string direction) =>
        Assert.StartsWith($"<p dir=\"{direction}\">", Render(markdown, SARA));

    [Theory]
    [InlineData("نشر جديد on Sunday morning", "rtl")]
    [InlineData("نشر on Sunday", "ltr")]
    [InlineData("نشر جديد on Sunday morning, then rest", "ltr")]
    public void A_block_is_right_to_left_from_two_words_in_five(string markdown, string direction) =>
        Assert.StartsWith($"<p dir=\"{direction}\">", Render(markdown));

    [Theory]
    [InlineData("مرحبا\n\n`x`\n\n2026", "<p dir=\"rtl\">2026</p>")]
    [InlineData("Hello\n\nمرحبا بكم جميعا في الفريق\n\n[@Sara](hasana:person/1)", "<p dir=\"rtl\"><span")]
    [InlineData("1.5\n\nمرحبا", "<p dir=\"rtl\">1.5</p>")]
    [InlineData("- مهمة جديدة\n- مهمة أخرى\n- done\n\n42", "<p dir=\"rtl\">42</p>")]
    [InlineData("مرحبا\n\n```\nlet x\n```\n\n42", "<p dir=\"rtl\">42</p>")]
    public void A_block_without_words_follows_the_block_before_it_or_else_the_whole_text(string markdown, string expected) =>
        Assert.Contains(expected, Render(markdown, SARA));

    [Theory]
    [InlineData("2026")]
    [InlineData("`تشغيل`")]
    [InlineData("https://example.com/مرحبا")]
    [InlineData("[@Sara](hasana:person/1)")]
    public void A_whole_text_without_words_is_left_to_right(string markdown) => Assert.StartsWith("<p dir=\"ltr\">", Render(markdown, SARA));

    [Fact]
    public void A_mixed_list_has_one_direction_and_isolates_the_items_of_the_other()
    {
        string html = Render("1. إصلاح الدخول إلى النظام\n2. Fix the login\n   - Nested in English\n   - متداخلة");

        Assert.Equal("<ol dir=\"rtl\">\n<li>إصلاح الدخول إلى النظام</li>\n<li><bdi dir=\"ltr\">Fix the login</bdi>\n<ul dir=\"rtl\">\n<li><bdi dir=\"ltr\">Nested in English</bdi></li>\n<li>متداخلة</li>\n</ul>\n</li>\n</ol>\n", html);
    }

    [Fact]
    public void A_list_with_space_between_its_items_keeps_their_text_on_the_side_of_its_bullets()
    {
        string html = Render("- إصلاح الدخول إلى النظام\n\n- Fix the login");

        Assert.Contains("<ul dir=\"rtl\">", html);
        Assert.Contains("<p dir=\"rtl\"><bdi dir=\"ltr\">Fix the login</bdi></p>", html);
    }

    [Fact]
    public void A_check_box_stands_outside_the_isolated_text_of_its_item()
    {
        string html = Render("- [x] إصلاح الدخول إلى النظام\n- [ ] Fix the login");

        Assert.Matches("<input [^>]*type=\"checkbox\"[^>]*/?> <bdi dir=\"ltr\">Fix the login</bdi>", html);
    }

    [Fact]
    public void A_quote_and_a_table_take_their_direction_from_all_their_text()
    {
        string quote = Render("> Release notes\n>\n> أصلحنا مشكلة الدخول إلى النظام\n>\n> - Fix");
        string table = Render("| Task | الحالة |\n|---|---|\n| Login | منتهية تماما اليوم |");

        Assert.StartsWith("<blockquote dir=\"rtl\">\n<p dir=\"ltr\">Release notes</p>\n<p dir=\"rtl\">", quote);
        Assert.Contains("<ul dir=\"ltr\">", quote);
        Assert.StartsWith("<table dir=\"rtl\">", table);
        Assert.Contains("<th dir=\"ltr\">Task</th>", table);
        Assert.Contains("<td dir=\"rtl\">منتهية تماما اليوم</td>", table);
    }

    [Theory]
    [InlineData("شغل `--filter X` الآن", "<code dir=\"ltr\">--filter X</code>")]
    [InlineData("انظر https://example.com/a_b?x=1&y=2، ثم عد", "انظر <bdi dir=\"ltr\">https://example.com/a_b?x=1&amp;y=2</bdi>، ثم عد")]
    [InlineData("انظر (https://example.com/a).", "(<bdi dir=\"ltr\">https://example.com/a</bdi>).")]
    [InlineData("انظر https://example.com/Hasana_(app)/", "<bdi dir=\"ltr\">https://example.com/Hasana_(app)/</bdi>")]
    [InlineData("انظر **https://example.com** أو http://b.example", "<strong><bdi dir=\"ltr\">https://example.com</bdi></strong> أو <bdi dir=\"ltr\">http://b.example</bdi>")]
    [InlineData("انظر www.example.com", "<bdi dir=\"ltr\">www.example.com</bdi>")]
    [InlineData("انظر <https://example.com>", "<a href=\"https://example.com\" dir=\"ltr\">https://example.com</a>")]
    [InlineData("انظر [https://example.com](https://example.com)", "<a href=\"https://example.com\"><bdi dir=\"ltr\">https://example.com</bdi></a>")]
    public void Code_and_addresses_are_isolated_left_to_right(string markdown, string expected) => Assert.Contains(expected, Render(markdown));

    [Theory]
    [InlineData("https://")]
    [InlineData("xhttps://example.com")]
    [InlineData("hasana:task/5")]
    public void What_is_no_web_address_is_not_isolated(string markdown) => Assert.DoesNotContain("<bdi", Render(markdown));

    [Theory]
    [InlineData(null, "<span class=\"mention\" dir=\"auto\">سارة &lt;علي&gt;</span>")]
    [InlineData("/teams/3", "<a href=\"/teams/3\" class=\"mention\" dir=\"auto\">سارة &lt;علي&gt;</a>")]
    public void A_mention_is_isolated_in_the_direction_of_its_name(string? address, string expected) =>
        Assert.Contains(expected, Render("Ask [@](hasana:person/1) (2)", (new MentionLink(MentionKind.Person, 1), new LinkedItem("سارة <علي>", address))));

    private static string Render(string markdown, params (MentionLink Link, LinkedItem Item)[] items) =>
        markdown.ParseMarkdown().ToHtml(items.ToDictionary(item => item.Link, item => item.Item));
}
