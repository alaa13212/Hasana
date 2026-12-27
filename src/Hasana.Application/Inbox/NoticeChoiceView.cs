using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>Whether the notices of <paramref name="Topic" /> go to a person's Push devices, and to them in Slack; null for Slack while it is not connected.</summary>
public sealed record NoticeChoiceView(NoticeTopic Topic, bool IsPushOn, bool? IsSlackOn)
{
    /// <summary>One for each topic, in their order, with Slack's when <paramref name="hasSlack" />: as <paramref name="chosen" /> says, else as it is at first.</summary>
    public static IReadOnlyList<NoticeChoiceView> ListOf(IReadOnlyCollection<NoticeChoice> chosen, bool hasSlack) => Enum.GetValues<NoticeTopic>()
        .Select(topic => new NoticeChoiceView(topic, NoticeChoice.IsOnAmong(chosen, new ChannelTopic(NoticeChannel.Push, topic)), hasSlack ? NoticeChoice.IsOnAmong(chosen, new ChannelTopic(NoticeChannel.Slack, topic)) : null)).ToList();

    /// <summary>The choice as <paramref name="form" /> changes it.</summary>
    public NoticeChoiceView With(NoticeChoiceForm form) => form.Channel == NoticeChannel.Push ? this with { IsPushOn = form.IsOn } : this with { IsSlackOn = form.IsOn };
}
