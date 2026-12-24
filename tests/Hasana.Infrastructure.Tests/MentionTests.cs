using Hasana.Domain.Comments;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Tests;

public sealed class MentionTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void The_mentions_of_a_text_are_its_person_task_and_project_links_in_order_without_repeats()
    {
        const string text = "Ask [@Sara](hasana:person/42) about [#118 x](hasana:task/118) in [Q1](hasana:project/7) with [Art](hasana:team/3) and [Plan](hasana:portfolio/2), then [@Sara again](hasana:person/42).";

        Assert.Equal(
            [
                new MentionLink(MentionKind.Person, 42), new MentionLink(MentionKind.Task, 118), new MentionLink(MentionKind.Project, 7),
                new MentionLink(MentionKind.Team, 3), new MentionLink(MentionKind.Portfolio, 2),
            ],
            text.Mentions(Ct));
    }

    [Fact]
    public void Attachments_unknown_kinds_bad_ids_other_links_and_code_are_not_mentions()
    {
        const string text = "![a.png](hasana:attachment/9) [p](hasana:person/x) [w](https://example.com) `[c](hasana:person/5)`\n\n```\n[d](hasana:task/6)\n```";

        Assert.Empty(text.Mentions(Ct));
    }

    [Fact]
    public void An_empty_text_has_no_mentions() => Assert.Empty(string.Empty.Mentions(Ct));

    [Theory]
    [InlineData("hasana:person/42", "Person", 42)]
    [InlineData("HASANA:task/1", "Task", 1)]
    [InlineData("hasana:project/7", "Project", 7)]
    [InlineData("hasana:team/3", "Team", 3)]
    [InlineData("hasana:portfolio/2", "Portfolio", 2)]
    public void A_hasana_address_names_its_kind_and_id(string address, string kind, long id)
    {
        Assert.True(MentionLink.TryParse(address, out MentionLink link));
        Assert.Equal(new MentionLink(Enum.Parse<MentionKind>(kind), id), link);
    }

    [Theory]
    [InlineData(MentionKind.Person, 42)]
    [InlineData(MentionKind.Task, 118)]
    [InlineData(MentionKind.Team, 3)]
    [InlineData(MentionKind.Project, 7)]
    [InlineData(MentionKind.Portfolio, 2)]
    public void The_address_a_kind_writes_is_the_address_that_reads_back_as_that_kind(MentionKind kind, long id)
    {
        Assert.True(MentionLink.TryParse(new MentionLink(kind, id).ToAddress(), out MentionLink link));
        Assert.Equal(new MentionLink(kind, id), link);
    }

    [Theory]
    [InlineData("hasana:person/42", MentionKind.Person)]
    [InlineData("HASANA:Task/abc", MentionKind.Task)]
    [InlineData("hasana:team/", MentionKind.Team)]
    [InlineData("hasana:project/1/2", MentionKind.Project)]
    [InlineData("hasana:portfolio", MentionKind.Portfolio)]
    public void A_hasana_address_names_its_kind_whatever_follows_it(string address, MentionKind kind)
    {
        Assert.True(MentionLink.TryParseKind(address, out MentionKind read));
        Assert.Equal(kind, read);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("https://example.com")]
    [InlineData("hasana:")]
    [InlineData("hasana:file/9")]
    [InlineData("hasana:unknown/3")]
    public void An_address_that_is_not_hasana_or_names_an_unknown_kind_has_no_kind(string? address) => Assert.False(MentionLink.TryParseKind(address, out _));

    [Theory]
    [InlineData("")]
    [InlineData("https://example.com")]
    [InlineData("hasana:person")]
    [InlineData("hasana:person/0")]
    [InlineData("hasana:person/+3")]
    [InlineData("hasana:person/ 3")]
    [InlineData("hasana:unknown/3")]
    [InlineData("hasana:file/9")]
    [InlineData("hasana:1/3")]
    public void Any_other_address_is_not_a_hasana_link(string address) => Assert.False(MentionLink.TryParse(address, out _));
}
