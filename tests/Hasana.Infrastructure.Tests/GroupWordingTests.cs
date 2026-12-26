using Hasana.Domain.Inbox;
using Hasana.Domain.Localisation;
using Hasana.Domain.People;
using Hasana.Infrastructure.Inbox;

namespace Hasana.Infrastructure.Tests;

/// <summary>The words of the row of an Inbox group and of a message about several tasks.</summary>
public sealed class GroupWordingTests
{
    public static readonly TheoryData<NoticeKind> KINDS = new(Enum.GetValues<NoticeKind>().Where(kind => NoticeFacts.Of(kind) is { CanGroup: true } or { IsDueDateMove: true }));

    [Theory]
    [InlineData("en", 2, "\u2068Sara\u2069 assigned you 2 tasks")]
    [InlineData("en", 12, "\u2068Sara\u2069 assigned you 12 tasks")]
    [InlineData("en", 1000, "\u2068Sara\u2069 assigned you 1,000 tasks")]
    [InlineData("ar", 2, "أُسندت إليك مهمتان بواسطة \u2068Sara\u2069")]
    [InlineData("ar", 3, "أُسندت إليك 3 مهام بواسطة \u2068Sara\u2069")]
    [InlineData("ar", 11, "أُسندت إليك 11 مهمة بواسطة \u2068Sara\u2069")]
    [InlineData("ar", 100, "أُسندت إليك 100 مهمة بواسطة \u2068Sara\u2069")]
    [InlineData("ar", 1000, "أُسندت إليك 1,000 مهمة بواسطة \u2068Sara\u2069")]
    public void The_count_takes_the_plural_form_of_the_language(string code, int count, string words) =>
        Assert.Equal(words, Write(new GroupWording(NoticeKind.Assigned, ActorKind.Person, "Sara", null, count), code));

    [Theory]
    [MemberData(nameof(KINDS))]
    public void Every_kind_that_groups_or_shares_a_message_has_words_for_every_plural_form_that_hold_the_count(NoticeKind kind)
    {
        foreach (string code in new[] { "en", "ar" })
        {
            Assert.NotEmpty(Write(new GroupWording(kind, ActorKind.Person, "Sara", "Art", 2), code));
            foreach (int count in new[] { 3, 11, 100 })
                Assert.Contains($"{count}", Write(new GroupWording(kind, ActorKind.Person, "Sara", "Art", count), code), StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("en", "Launch", "The rules of \u2068Launch\u2069 assigned you 2 tasks")]
    [InlineData("en", "", "A rule assigned you 2 tasks")]
    [InlineData("ar", "Launch", "أُسندت إليك مهمتان بواسطة قواعد المشروع \u2068Launch\u2069")]
    [InlineData("ar", "", "أُسندت إليك مهمتان بواسطة إحدى القواعد")]
    public void Rules_go_by_their_project_when_the_reader_may_know_it(string code, string project, string words) =>
        Assert.Equal(words, Write(new GroupWording(NoticeKind.Assigned, ActorKind.Rule, project, null, 2), code));

    [Theory]
    [InlineData("en", "Outside sent 2 tasks to \u2068Art\u2069's Intake")]
    [InlineData("ar", "وصلت مهمتان إلى طلبات فريق \u2068Art\u2069 من شخص من الخارج")]
    public void Requests_from_outside_go_by_the_words_for_outside(string code, string words) =>
        Assert.Equal(words, Write(new GroupWording(NoticeKind.LandedInIntake, ActorKind.Outside, string.Empty, "Art", 2), code));

    [Theory]
    [InlineData("en", 2, "2 requests from outside through \u2068Banner request\u2069")]
    [InlineData("en", 1000, "1,000 requests from outside through \u2068Banner request\u2069")]
    [InlineData("ar", 2, "وصل طلبان من الخارج عبر \u2068Banner request\u2069")]
    [InlineData("ar", 3, "وصلت 3 طلبات من الخارج عبر \u2068Banner request\u2069")]
    [InlineData("ar", 12, "وصل 12 طلبًا من الخارج عبر \u2068Banner request\u2069")]
    [InlineData("ar", 100, "وصل 100 طلب من الخارج عبر \u2068Banner request\u2069")]
    public void Requests_from_outside_go_by_their_form_when_the_reader_may_know_it(string code, int count, string words)
    {
        foreach (NoticeKind kind in NoticeFacts.ARRIVALS)
            Assert.Equal(words, Write(new GroupWording(kind, ActorKind.Outside, string.Empty, "Art", count) { OutsideForm = "Banner request" }, code));
    }

    private static string Write(GroupWording wording, string code) => new NoticeWriter().WriteGroup(wording, Language.Find(code)!);
}
