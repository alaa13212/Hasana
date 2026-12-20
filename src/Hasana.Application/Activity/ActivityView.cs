using Hasana.Application.People;
using Hasana.Domain.Activity;

namespace Hasana.Application.Activity;

/// <summary>One entry of a task's activity history, with who made the change, the person it assigned the task to, and any reason.</summary>
/// <param name="RevisionId">The id to ask <see cref="ITaskActivityService.GetDescriptionChangesAsync" /> by, when the entry is a description change that kept what it changed.</param>
/// <param name="ReasonTaskId">The id of the task named as the reason, when the reader may read it.</param>
public sealed record ActivityView(
    PersonSummary Actor,
    DateTimeOffset At,
    ActivityKind Kind,
    string? From,
    string? To,
    PersonSummary? Target,
    string? Reason = null,
    long? RevisionId = null,
    bool IsByGitHub = false,
    long? ReasonTaskId = null);
