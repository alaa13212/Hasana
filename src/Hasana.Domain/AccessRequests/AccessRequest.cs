using System.ComponentModel.DataAnnotations;
using System.Linq.Expressions;
using Hasana.Domain.Activity;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Teams;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Domain.AccessRequests;

/// <summary>A reader's request to be added as a Project member of a project, or a Portfolio member of a portfolio, they may not read.</summary>
[Index(nameof(ProjectId))]
[Index(nameof(PortfolioId))]
public sealed class AccessRequest
{
    public const int MAX_REASON_LENGTH = TaskActivity.MAX_VALUE_LENGTH;

    public long Id { get; set; }

    public long RequesterId { get; set; }

    /// <summary>The id of the project asked for; null when a portfolio is.</summary>
    public long? ProjectId { get; set; }

    /// <summary>The id of the portfolio asked for; null when a project is.</summary>
    public long? PortfolioId { get; set; }

    public AccessRequestState State { get; set; }

    /// <summary>The id of the lead or Dispatcher who answered; null while open or when it closed by itself.</summary>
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

    public Person? AnsweredBy { get; set; }

    /// <summary>The project or portfolio asked for.</summary>
    public AccessItem Item => AccessItem.Of(ProjectId, PortfolioId);

    /// <summary>The name of the item asked for; read with <see cref="Project" /> or <see cref="Portfolio" />.</summary>
    public string ItemName => Project?.Name ?? Portfolio!.Name;

    /// <summary>The team owning the item asked for; read with the item's team.</summary>
    public Team ItemTeam => Project?.Team ?? Portfolio!.Team;

    /// <summary>Whether the request waits for an answer.</summary>
    public bool IsOpen => State == AccessRequestState.Open;

    /// <summary>The open request of <paramref name="asked" />'s requester for <paramref name="item" />.</summary>
    public static AccessRequest For(AccessItem item, AccessAct asked) => new()
    {
        RequesterId = asked.PersonId,
        ProjectId = item.ProjectId,
        PortfolioId = item.PortfolioId,
        State = AccessRequestState.Open,
        CreatedAt = asked.At,
    };

    /// <summary>The requests asking for <paramref name="item" />.</summary>
    public static Expression<Func<AccessRequest, bool>> AskingFor(AccessItem item)
    {
        long? projectId = item.ProjectId;
        long? portfolioId = item.PortfolioId;
        return request => request.ProjectId == projectId && request.PortfolioId == portfolioId;
    }

    /// <summary>Records that <paramref name="answer" />'s person granted the request.</summary>
    public void Grant(AccessAct answer) => Close(AccessRequestState.Granted, answer);

    /// <summary>Records that <paramref name="answer" />'s person declined the request, saying <paramref name="reason" /> if anything.</summary>
    public void Decline(AccessAct answer, string? reason)
    {
        Close(AccessRequestState.Declined, answer);
        Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
    }

    /// <summary>Records that the request closed by itself at <paramref name="at" />, as its requester may read the item another way or it is gone.</summary>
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
