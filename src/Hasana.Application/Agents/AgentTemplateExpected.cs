using Hasana.Application.Extensions;
using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

// ReSharper disable NotAccessedPositionalProperty.Global, UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>An Expected deliverable of a task in a Task template, as an agent reads it.</summary>
public sealed record AgentTemplateExpected(long Id, string Name, string? Kind, DeliverableCarries? Carries, string? Note) : AgentExpectedBase(Id, Name, Kind, Carries, Note)
{
    /// <summary>Whether the person named to approve it is deactivated, or the team retired.</summary>
    public bool IsApproverGone { get; init; }

    /// <summary>What <paramref name="item" /> of a template shows.</summary>
    public static AgentTemplateExpected From(ExpectedDeliverableView item) => new(item.Id, item.GoesBy.ForAgent(), item.Kind?.NameForAgent(), item.Kind?.Carries, item.Note.Length == 0 ? null : item.Note)
    {
        KindId = item.Kind?.Id,
        LinkHost = item.Kind is { LinkHost.Length: > 0 } kind ? kind.LinkHost : null,
        Approver = AgentExpectedApprover.From(item.Approver),
        IsApproverGone = item.Approver is { IsGone: true },
    };
}
