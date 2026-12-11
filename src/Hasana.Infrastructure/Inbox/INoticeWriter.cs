using Hasana.Domain.Localisation;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Words notices, each in the language its reader gets it in.</summary>
internal interface INoticeWriter
{
    /// <summary>The words of <paramref name="wording" /> in <paramref name="language" />, with every name set off so it reads in its own direction.</summary>
    string Write(NoticeWording wording, Language language);
}
