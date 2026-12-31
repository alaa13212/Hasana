using Hasana.Domain.Localisation;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.DailyRoutines;

namespace Hasana.Infrastructure.Inbox;

/// <summary>Words notices and the reminder of the Daily routine, each in the language its reader gets it in.</summary>
internal interface INoticeWriter
{
    /// <summary>The words of <paramref name="wording" /> in <paramref name="language" />, with every name set off so it reads in its own direction.</summary>
    string Write(NoticeWording wording, Language language);

    /// <summary>The sentence of <paramref name="wording" /> that counts several tasks, in <paramref name="language" />, with every name set off so it reads in its own direction.</summary>
    string WriteGroup(GroupWording wording, Language language);

    /// <summary>The words that <paramref name="count" /> more notices tell about the same task, in <paramref name="language" />.</summary>
    string WriteMore(int count, Language language);

    /// <summary>What heads a Deliverable, <paramref name="heading" />, in <paramref name="language" />.</summary>
    string WriteHeading(DeliverableHeading heading, Language language);

    /// <summary>The words of the reminder that <paramref name="left" /> is left of the Daily routine, in its person's language.</summary>
    MessageText WriteDailyRoutine(DailyRoutineLeft left);

    /// <summary>The words of the link that opens a message in Hasana, in <paramref name="language" />.</summary>
    string WriteOpen(Language language);
}
