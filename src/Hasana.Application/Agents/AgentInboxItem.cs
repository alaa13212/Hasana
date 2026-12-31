using Hasana.Application.Inbox;
using Hasana.Domain.Extensions;
using Hasana.Domain.Inbox;

// ReSharper disable UnusedAutoPropertyAccessor.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>An Inbox item as an agent reads it.</summary>
public sealed record AgentInboxItem
{
    public required long Id { get; init; }

    public required NoticeKind Kind { get; init; }

    public required string Text { get; init; }

    /// <summary>The name of who made the change.</summary>
    public required string Actor { get; init; }

    public required DateTimeOffset At { get; init; }

    public required bool IsNew { get; init; }

    /// <summary>Whether it waits for the person's own verdict, decision, Wizard round answers or answer to an Access request.</summary>
    public required bool IsWaitingForAnswer { get; init; }

    /// <summary>Whether what it asked is dealt with, by the person or another.</summary>
    public required bool IsSettled { get; init; }

    /// <summary>The Decision request's question, the title of the Wizard round, or the name of the Deliverable or else its kind or place when it is one of several; null for none.</summary>
    public required string? Asked { get; init; }

    /// <summary>The date what it asks is wanted by; null for none.</summary>
    public required DateOnly? WantedBy { get; init; }

    public required long? TaskId { get; init; }

    public required long? ProjectId { get; init; }

    public required long? TeamId { get; init; }

    public required long? PortfolioId { get; init; }

    public required long? GoalId { get; init; }

    /// <summary>When a snoozed item comes back; null for any other.</summary>
    public required DateTimeOffset? SnoozedUntil { get; init; }

    /// <summary>The item <paramref name="item" /> shows.</summary>
    public static AgentInboxItem From(InboxItemView item) => new()
    {
        Id = item.Id,
        Kind = item.Kind,
        Text = item.Text.WithoutIsolates(),
        Actor = item.Actor.Name,
        At = item.At,
        IsNew = item.IsNew,
        IsWaitingForAnswer = item.IsWaitingForAnswer,
        IsSettled = item.IsDealtWith,
        Asked = item.Asked,
        WantedBy = item.Standing.DueDate,
        TaskId = item.TaskId,
        ProjectId = item.ProjectId,
        TeamId = item.TeamId,
        PortfolioId = item.PortfolioId,
        GoalId = item.GoalId,
        SnoozedUntil = item.SnoozedUntil,
    };
}
