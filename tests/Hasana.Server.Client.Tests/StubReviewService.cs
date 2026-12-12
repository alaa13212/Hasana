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

    public List<RequestApprovalForm> Requests { get; } = new();

    public List<RequestApprovalForm> Changes { get; } = new();

    public List<long> Cancellations { get; } = new();

    public List<VerdictForm> Verdicts { get; } = new();

    public List<long> Resubmissions { get; } = new();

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

    public Task ResubmitAsync(long taskId, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Resubmissions.Add(taskId);
        return Task.CompletedTask;
    }

    public Task GiveVerdictAsync(VerdictForm form, CancellationToken cancellationToken)
    {
        RefuseIfSet();
        Verdicts.Add(new VerdictForm { TaskId = form.TaskId, Round = form.Round, Verdict = form.Verdict, Comment = form.Comment });
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<PersonSummary>> GetCandidatesAsync(long taskId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<PersonSummary>>([OMAR, SARA]);

    private static RequestApprovalForm CopyOf(RequestApprovalForm form) =>
        new() { TaskId = form.TaskId, ReviewerIds = form.ReviewerIds.ToList(), Rule = form.Rule, ApprovalsAsked = form.ApprovalsAsked };

    private void RefuseIfSet()
    {
        if (Refusal is { } refusal)
            throw new RefusedException(refusal);
    }
}
