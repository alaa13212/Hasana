using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Words notices, each in the language its reader gets it in.</summary>
internal interface INoticeWriter
{
    /// <summary>The words of <paramref name="wording" /> in <paramref name="language" />, with every name set off so it reads in its own direction.</summary>
    string Write(NoticeWording wording, Language language);

    /// <summary>The words of the row <paramref name="wording" /> describes in <paramref name="language" />, with every name set off so it reads in its own direction.</summary>
    string WriteGroup(GroupWording wording, Language language);

    /// <summary>The words that <paramref name="count" /> more notices tell about the same task, in <paramref name="language" />.</summary>
    string WriteMore(int count, Language language);
}
