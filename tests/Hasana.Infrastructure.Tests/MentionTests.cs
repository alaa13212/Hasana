using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.RichText;

namespace Hasana.Infrastructure.Tests;

public sealed class MentionTests
{
    [Fact]
    public void The_mentions_of_a_text_are_its_person_task_and_project_links_in_order_without_repeats()
    {
        const string text = "Ask [@Sara](hasana:person/42) about [#118 x](hasana:task/118) in [Q1](hasana:project/7) with [Art](hasana:team/3) and [Plan](hasana:portfolio/2), then [@Sara again](hasana:person/42).";

        Assert.Equal(
            [
                new HasanaLink(HasanaLinkKind.Person, 42), new HasanaLink(HasanaLinkKind.Task, 118), new HasanaLink(HasanaLinkKind.Project, 7),
                new HasanaLink(HasanaLinkKind.Team, 3), new HasanaLink(HasanaLinkKind.Portfolio, 2),
            ],
            text.Mentions());
    }

    [Fact]
    public void Attachments_unknown_kinds_bad_ids_other_links_and_code_are_not_mentions()
    {
        const string text = "![a.png](hasana:attachment/9) [p](hasana:person/x) [w](https://example.com) `[c](hasana:person/5)`\n\n```\n[d](hasana:task/6)\n```";

        Assert.Empty(text.Mentions());
    }

    [Fact]
    public void An_empty_text_has_no_mentions() => Assert.Empty(string.Empty.Mentions());

    [Theory]
    [InlineData("hasana:person/42", "Person", 42)]
    [InlineData("HASANA:task/1", "Task", 1)]
    [InlineData("hasana:project/7", "Project", 7)]
    [InlineData("hasana:team/3", "Team", 3)]
    [InlineData("hasana:portfolio/2", "Portfolio", 2)]
    [InlineData("hasana:attachment/9", "Attachment", 9)]
    public void A_hasana_address_names_its_kind_and_id(string address, string kind, long id)
    {
        Assert.True(HasanaLink.TryParse(address, out HasanaLink link));
        Assert.Equal(new HasanaLink(Enum.Parse<HasanaLinkKind>(kind), id), link);
    }

    [Theory]
    [InlineData("")]
    [InlineData("https://example.com")]
    [InlineData("hasana:person")]
    [InlineData("hasana:person/0")]
    [InlineData("hasana:person/+3")]
    [InlineData("hasana:person/ 3")]
    [InlineData("hasana:unknown/3")]
    public void Any_other_address_is_not_a_hasana_link(string address) => Assert.False(HasanaLink.TryParse(address, out _));
}
