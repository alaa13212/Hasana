using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.Activity;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.AccessRequests;

/// <summary>A reader's request to be added as a member of a project, portfolio or goal they may not read.</summary>
[Index(nameof(ProjectId))]
[Index(nameof(PortfolioId))]
[Index(nameof(GoalId))]
public sealed class AccessRequest : IAccessItemReference
{
    public const int MAX_REASON_LENGTH = TaskActivity.MAX_VALUE_LENGTH;

    public long Id { get; set; }

    public long RequesterId { get; set; }

    /// <summary>The id of the project asked for; null when the request asks for no project.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio asked for; null when the request asks for no portfolio.</summary>
    public long? PortfolioId { get; set; }

    /// <summary>The id of the goal asked for; null when the request asks for no goal.</summary>
    public long? GoalId { get; set; }

    public AccessRequestState State { get; set; }

    /// <summary>The id of the person who answered; null while open or when it closed by itself.</summary>
    public long? AnsweredById { get; set; }

    /// <summary>Why the request was declined; null when no reason was given or it was not declined.</summary>
    [StringLength(MAX_REASON_LENGTH)] public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>When the request was answered or closed by itself; null while open.</summary>
    public DateTimeOffset? ClosedAt { get; set; }

    public Person Requester { get; set; } = null!;

    public Project? Project { get; set; }

    /// <summary>The portfolio asked for, whose deletion takes the request with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Portfolio? Portfolio { get; set; }

    /// <summary>The goal asked for, whose deletion takes the request with it.</summary>
    [DeleteBehavior(DeleteBehavior.Cascade)]
    public Goal? Goal { get; set; }

    public Person? AnsweredBy { get; set; }

    /// <summary>The project, portfolio or goal asked for.</summary>
    public AccessItem Item => AccessItem.Of(this);

    /// <summary>The name of the item asked for; read with <see cref="Project" />, <see cref="Portfolio" /> or <see cref="Goal" />.</summary>
    public string ItemName => Project?.Name ?? Portfolio?.Name ?? Goal!.Name;

    /// <summary>The team owning the item asked for, null for an Organisation goal; read with the item's team.</summary>
    public Team? ItemTeam => Project?.Team ?? Portfolio?.Team ?? Goal?.Team;

    /// <summary>Whether the request waits for an answer.</summary>
    public bool IsOpen => State == AccessRequestState.Open;

    /// <summary>The open request of <paramref name="asked" />'s requester for <paramref name="item" />.</summary>
    public static AccessRequest For(AccessItem item, AccessAct asked) => new()
    {
        RequesterId = asked.PersonId,
        ProjectId = item.ProjectId,
        PortfolioId = item.PortfolioId,
        GoalId = item.GoalId,
        State = AccessRequestState.Open,
        CreatedAt = asked.At,
    };

    /// <summary>The requests asking for <paramref name="item" />.</summary>
    public static Expression<Func<AccessRequest, bool>> AskingFor(AccessItem item)
    {
        long? projectId = item.ProjectId;
        long? portfolioId = item.PortfolioId;
        long? goalId = item.GoalId;
        return request => request.ProjectId == projectId && request.PortfolioId == portfolioId && request.GoalId == goalId;
    }

    /// <summary>Records that <paramref name="answer" />'s person granted the request.</summary>
    public void Grant(AccessAct answer) => Close(AccessRequestState.Granted, answer);

    /// <summary>Records that <paramref name="answer" />'s person declined the request, saying <paramref name="reason" /> if anything.</summary>
    public void Decline(AccessAct answer, string? reason)
    {
        Close(AccessRequestState.Declined, answer);
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    /// <summary>Records that the request closed by itself at <paramref name="at" />, as its requester may read the item another way, the item is gone or the requester is deactivated.</summary>
    public void CloseAsNoLongerNeeded(DateTimeOffset at)
    {
        State = AccessRequestState.NoLongerNeeded;
        ClosedAt = at;
    }

    private void Close(AccessRequestState state, AccessAct answer)
    {
        State = state;
        AnsweredById = answer.PersonId;
        ClosedAt = answer.At;
    }
}
