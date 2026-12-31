using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Activity;

/// <summary>Something an agent of a person did: a change of a task or a project, a comment, a request for a review, a verdict or an answer to a Decision request.</summary>
/// <param name="EntryId">The id of what records the action, among those of its <paramref name="Kind" />.</param>
public sealed record AgentActionView(AgentActionKind Kind, long EntryId, AgentActionPlace Place, ActorSummary Actor, DateTimeOffset At)
{
    /// <summary>The entry of the task's Activity history; null when the agent did anything else.</summary>
    public ActivityView? Change { get; init; }

    /// <summary>The entry of the project's activity history; null when the agent did anything else.</summary>
    public ProjectActivityView? ProjectChange { get; init; }

    /// <summary>The start of the comment in plain words, empty for one that only shows files; null when the agent did anything else.</summary>
    public string? CommentStart { get; init; }

    /// <summary>What the deliverable the agent asked a review of goes by; null for one that has neither a name nor a kind, and when the agent did anything else.</summary>
    public ExpectedDeliverableName? Deliverable { get; init; }

    /// <summary>The verdict the agent gave; null when it did anything else.</summary>
    public Verdict? Verdict { get; init; }

    /// <summary>The team's words for the verdicts; null for Hasana's.</summary>
    public VerdictNames? VerdictNames { get; init; }

    /// <summary>What the agent answered a Decision request with; null when it did anything else.</summary>
    public DecisionOutcome? Decision { get; init; }

    /// <summary>The comment an agent wrote, which needs its author loaded.</summary>
    public static AgentActionView From(Comment comment, AgentCommentReadout readout) =>
        new(AgentActionKind.Comment, comment.Id, readout.Place, ActorSummary.Of(comment.Author, comment.AuthorKind), comment.CreatedAt) { CommentStart = readout.Start };

    /// <summary>The verdict an agent gave at <paramref name="place" />, which needs its reviewer and deliverable loaded.</summary>
    public static AgentActionView From(AgentActionPlace place, ReviewVerdict verdict) =>
        new(AgentActionKind.Verdict, verdict.Id, place, ActorSummary.Of(verdict.Reviewer, ActorKind.Agent), verdict.At) { Verdict = verdict.Kind, VerdictNames = verdict.Round.Deliverable.Verdicts };

    /// <summary>The request for the review <paramref name="round" /> an agent made at <paramref name="place" />, which needs its author and its deliverable with the kind loaded.</summary>
    public static AgentActionView From(AgentActionPlace place, ReviewRound round) =>
        new(AgentActionKind.ReviewRequest, round.Id, place, ActorSummary.Of(round.Author, ActorKind.Agent), round.SubmittedAt) { Deliverable = round.Deliverable is { Name.Length: 0, Kind: null } ? null : ExpectedDeliverableName.Of(round.Deliverable.Name, round.Deliverable.Kind is { } kind ? (kind.Name, kind.Carries) : null) };

    /// <summary>The answer an agent gave in <paramref name="round" /> of a Decision request at <paramref name="place" />, which needs its decider loaded.</summary>
    public static AgentActionView From(AgentActionPlace place, DecisionRound round) =>
        new(AgentActionKind.DecisionAnswer, round.Id, place, ActorSummary.Of(round.Decider!, ActorKind.Agent), round.DecidedAt!.Value) { Decision = round.Outcome };

    /// <summary>The change <paramref name="change" /> an agent made to the task at <paramref name="place" />.</summary>
    public static AgentActionView From(AgentActionPlace place, ActivityView change) => new(AgentActionKind.TaskChange, change.Id, place, change.Actor, change.At) { Change = change };

    /// <summary>The change <paramref name="change" /> an agent made to <paramref name="project" />.</summary>
    public static AgentActionView From(Project project, ProjectActivityView change) =>
        new(AgentActionKind.ProjectChange, change.Id, new AgentActionPlace(null, null, project.Id, project.Name), change.Actor, change.At) { ProjectChange = change };
}
