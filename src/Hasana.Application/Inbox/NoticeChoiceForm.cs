using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Inbox;

/// <summary>Whether the caller wants the notices of a topic through a Notice channel.</summary>
public sealed class NoticeChoiceForm
{
    [DefinedValue(Refusal.UnknownNoticeChannel)]
    public NoticeChannel Channel { get; set; }

    [DefinedValue(Refusal.UnknownNoticeTopic)]
    public NoticeTopic Topic { get; set; }

    public bool IsOn { get; set; }
}
