using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.Reviews;

namespace Hasana.Server.Client.Tests;

/// <summary>An <see cref="IReviewService" /> that records what it is asked and offers two reviewers.</summary>
internal sealed class StubReviewService : IReviewService
{
    public static readonly PersonSummary SARA = new(11, "Sara Nasser", "sara@alnoor.example");
    public static readonly PersonSummary OMAR = new(12, "Omar Salem", "omar@alnoor.example");

    /// <summary>What every change refuses with, or null to accept it.</summary>
    public Refusal? Refusal { get; set; }

    /// <summary>What <see cref="GetRequestOptionsAsync" /> refuses with, or null to return options.</summary>
    public Refusal? OptionsRefusal { get; set; }

    public List<RequestApprovalForm> Requests { get; } = new();

    public List<RequestApprovalForm> Changes { get; } = new();

    public List<long> Cancellations { get; } = new();

    public List<VerdictForm> Verdicts { get; } = new();

    public List<ResubmitForm> Resubmissions { get; } = new();

    /// <summary>The reviewers the project requires.</summary>
    public IReadOnlyList<PersonSummary> Required { get; set; } = [];

    public Task RequestApprovalAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Requests.Add(CopyOf(form));
        return Task.CompletedTask;
    }

    public Task ChangeRequestAsync(RequestApprovalForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Changes.Add(CopyOf(form));
        return Task.CompletedTask;
    }

    public Task CancelRequestAsync(long taskId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Cancellations.Add(taskId);
        return Task.CompletedTask;
    }

    public Task ResubmitAsync(ResubmitForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Resubmissions.Add(form);
        return Task.CompletedTask;
    }

    public Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Verdicts.Add(new VerdictForm { TaskId = form.TaskId, DeliverableId = form.DeliverableId, Round = form.Round, Revision = form.Revision, Verdict = form.Verdict, Comment = form.Comment });
        return Task.CompletedTask;
    }

    public Task<ReviewRequestOptions> GetRequestOptionsAsync(long taskId, CancellationToken cancellationToken) =>
        OptionsRefusal is { } refusal ? throw new RefusedException(refusal) : Task.FromResult(new ReviewRequestOptions([OMAR, SARA], Required));

    private static RequestApprovalForm CopyOf(RequestApprovalForm form) => new()
    {
        TaskId = form.TaskId,
        Deliverables = form.Deliverables.Select(part => new DeliverableForm
        {
            Id = part.Id,
            Name = part.Name,
            IsOptional = part.IsOptional,
            ReviewerIds = part.ReviewerIds.ToList(),
            Rule = part.Rule,
            ApprovalsAsked = part.ApprovalsAsked,
        }).ToList(),
    };

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
