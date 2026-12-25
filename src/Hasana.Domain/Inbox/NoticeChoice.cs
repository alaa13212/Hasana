using Hasana.Domain.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.Inbox;

/// <summary>Whether a person wants the notices of a topic through a Notice channel, once they chose.</summary>
[PrimaryKey(nameof(PersonId), nameof(Channel), nameof(Topic))]
public sealed class NoticeChoice
{
    public long PersonId { get; set; }

    public NoticeChannel Channel { get; set; }

    public NoticeTopic Topic { get; set; }

    public bool IsOn { get; set; }

    public Person Person { get; set; } = null!;

    /// <summary>Whether the person who made the choices <paramref name="chosen" /> gets those of <paramref name="wanted" />.</summary>
    public static bool IsOnAmong(IEnumerable<NoticeChoice> chosen, ChannelTopic wanted) =>
        chosen.FirstOrDefault(choice => choice.Channel == wanted.Channel && choice.Topic == wanted.Topic)?.IsOn ?? IsOnAtFirst(wanted.Topic);

    /// <summary>Whether the notices of <paramref name="topic" /> are sent through a channel to a person who chose nothing about them there.</summary>
    private static bool IsOnAtFirst(NoticeTopic topic) => topic != NoticeTopic.RestOfActivity;
}
