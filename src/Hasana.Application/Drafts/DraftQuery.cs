using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Drafts;

namespace Hasana.Application.Drafts;

/// <summary>Names one of the caller's drafts: the task and the kind.</summary>
public sealed class DraftQuery
{
    public long TaskId { get; set; }

    [DefinedValue(Refusal.UnknownDraftKind)]
    public DraftKind Kind { get; set; }
}
