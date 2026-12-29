using Hasana.Application.People;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Activity;

/// <summary>Something an agent of a person did to a task: a change, a comment, a verdict or an answer to a Decision request.</summary>
/// <param name="ProjectId">The project whose page shows the task to the caller, or null when no readable project page does.</param>
/// <param name="Change">The entry of the task's activity history, or null when the agent did anything else.</param>
public sealed record AgentActionView(long TaskId, string TaskName, long? ProjectId, ActorSummary Actor, DateTimeOffset At, ActivityView? Change = null)
{
    /// <summary>The verdict the agent gave; null when it did anything else.</summary>
    public Verdict? Verdict { get; init; }

    /// <summary>The team's words for the verdicts; null for Hasana's.</summary>
    public VerdictNames? VerdictNames { get; init; }

    /// <summary>What the agent answered a Decision request with; null when it did anything else.</summary>
    public DecisionOutcome? Decision { get; init; }

    /// <summary>The comment an agent wrote on <paramref name="task" />, which needs its author loaded.</summary>
    public static AgentActionView From(AgentActionTask task, Comment comment) => new(task.Id, task.Name, task.ProjectId, ActorSummary.Of(comment.Author, comment.AuthorKind), comment.CreatedAt);

    /// <summary>The verdict an agent gave on <paramref name="task" />, which needs its reviewer and deliverable loaded.</summary>
    public static AgentActionView From(AgentActionTask task, ReviewVerdict verdict) =>
        new(task.Id, task.Name, task.ProjectId, ActorSummary.Of(verdict.Reviewer, ActorKind.Agent), verdict.At) { Verdict = verdict.Kind, VerdictNames = verdict.Round.Deliverable.Verdicts };

    /// <summary>The answer an agent gave in <paramref name="round" /> of a Decision request on <paramref name="task" />, which needs its decider loaded.</summary>
    public static AgentActionView From(AgentActionTask task, DecisionRound round) =>
        new(task.Id, task.Name, task.ProjectId, ActorSummary.Of(round.Decider!, ActorKind.Agent), round.DecidedAt!.Value) { Decision = round.Outcome };

    /// <summary>The change <paramref name="change" /> an agent made to <paramref name="task" />.</summary>
    public static AgentActionView From(AgentActionTask task, ActivityView change) => new(task.Id, task.Name, task.ProjectId, change.Actor, change.At, change);
}
