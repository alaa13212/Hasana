namespace Hasana.Domain.Inbox;

/// <summary>The notices of <paramref name="Topic" /> as they go through <paramref name="Channel" />.</summary>
public readonly record struct ChannelTopic(NoticeChannel Channel, NoticeTopic Topic);
