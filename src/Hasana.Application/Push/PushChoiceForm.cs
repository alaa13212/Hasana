using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Inbox;

namespace Hasana.Application.Push;

/// <summary>Whether the caller wants the notices of a topic as push messages.</summary>
public sealed class PushChoiceForm
{
    [DefinedValue(Refusal.UnknownNoticeTopic)]
    public NoticeTopic Topic { get; set; }

    public bool IsOn { get; set; }
}
